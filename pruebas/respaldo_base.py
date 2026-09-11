"""
Verifica el respaldo de la base desde la interfaz: que se genere, que quede cifrado en el almacén,
que se descargue descifrado y —lo que de verdad importa— que se pueda restaurar.
Un respaldo que no se restaura no es un respaldo.
"""
from __future__ import annotations

import json
import os
import subprocess
import sys
import time

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

from playwright.sync_api import sync_playwright

from comun import API, WEB, credenciales

USUARIO, CLAVE = credenciales()

resultados: list[tuple[str, bool, str]] = []


def check(nombre, ok, detalle=""):
    resultados.append((nombre, bool(ok), detalle))


def call(metodo, ruta, cuerpo=None, token=None):
    cmd = ["curl", "-s", "-X", metodo, f"{API}{ruta}"]
    if token:
        cmd += ["-H", f"Authorization: Bearer {token}"]
    if cuerpo is not None:
        cmd += ["-H", "Content-Type: application/json", "-d", json.dumps(cuerpo)]
    salida = subprocess.run(cmd, capture_output=True).stdout
    return json.loads(salida) if salida.strip() else None


def publico() -> str:
    """URL base del bucket, para comprobar qué ve quien dé con el objeto sin credenciales."""
    valores = {}
    ruta = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), ".env")
    if os.path.exists(ruta):
        for linea in open(ruta, encoding="utf-8"):
            if "=" in linea and not linea.strip().startswith("#"):
                clave, valor = linea.split("=", 1)
                valores[clave.strip()] = valor.strip().strip('"')
    bucket = valores.get("S3_BUCKET", "")
    region = valores.get("S3_REGION", "us-east-1")
    prefijo = valores.get("S3_KEY_PREFIX", "Helpdesk")
    return f"https://{bucket}.s3.{region}.amazonaws.com/{prefijo}"


def psql(base: str, consulta: str) -> str:
    r = subprocess.run(
        ["docker", "exec", "-i", "helpdesk-postgres",
         "psql", "-U", "helpdesk", "-d", base, "-tAc", consulta],
        capture_output=True, text=True)
    return r.stdout.strip()


def main() -> int:
    tok = call("POST", "/auth/login", {"email": USUARIO, "password": CLAVE})["accessToken"]
    tmp = os.environ.get("TMPDIR", "/tmp").rstrip("/")
    descargado = f"{tmp}/respaldo_prueba.dump"
    base_prueba = "verificar_respaldo_prueba"
    run_id = None

    estado = call("GET", "/backups/status", token=tok)
    check("el servidor puede respaldar", (estado or {}).get("canBackup") is True,
          str((estado or {}).get("tool"))[:80])
    check("pg_dump coincide con la versión del servidor",
          "17." in (estado or {}).get("tool", ""), str((estado or {}).get("tool"))[:60])

    try:
        r = call("POST", "/backups", None, tok)
        run_id = (r or {}).get("id")
        check("se pide el respaldo desde la API", run_id is not None, str(r)[:90])

        # Mientras corre no se debe poder lanzar otro: dos volcados a la vez sólo compiten.
        segundo = call("POST", "/backups", None, tok)
        check("no se puede lanzar otro mientras corre",
              segundo is None or "id" not in segundo or segundo.get("id") == run_id,
              str(segundo)[:80])

        detalle = None
        for _ in range(40):
            detalle = call("GET", f"/backups/{run_id}", token=tok)
            if detalle and detalle.get("status") != "Running":
                break
            time.sleep(2)

        check("el respaldo termina bien", (detalle or {}).get("status") == "Completed",
              str((detalle or {}).get("error"))[:120])
        check("cuenta las tablas del volcado", (detalle or {}).get("tableCount", 0) > 20,
              str((detalle or {}).get("tableCount")))
        check("queda marcado como cifrado", (detalle or {}).get("isEncrypted") is True)

        # ---- lo guardado en el almacén NO debe ser legible ----
        cifrado = subprocess.run(
            ["curl", "-s", "-H", f"Authorization: Bearer {tok}",
             f"{API}/backups/{run_id}/download", "-o", descargado, "-w", "%{http_code}"],
            capture_output=True, text=True).stdout
        check("la descarga responde", cifrado == "200", cifrado)

        with open(descargado, "rb") as fh:
            cabecera = fh.read(5)
        check("lo descargado es un volcado de Postgres, ya descifrado",
              cabecera == b"PGDMP", str(cabecera))

        # El bucket es de lectura pública: lo guardado NO debe poder leerse sin la clave.
        ruta = psql("helpdesk", f"select \"StoragePath\" from backup_runs where \"Id\"='{run_id}'")
        objeto = subprocess.run(
            ["docker", "exec", "helpdesk-api", "curl", "-s", "--max-time", "20", "-o", "/tmp/obj.bin",
             "-w", "%{http_code}", f"{publico()}/{ruta}"], capture_output=True, text=True).stdout
        if objeto == "200":
            cabecera = subprocess.run(
                ["docker", "exec", "helpdesk-api", "head", "-c", "8", "/tmp/obj.bin"],
                capture_output=True).stdout
            check("lo que queda en el almacén está cifrado", cabecera == b"CSTDBK01", str(cabecera))
            legible = subprocess.run(
                ["docker", "exec", "helpdesk-api", "grep", "-ac", "employees", "/tmp/obj.bin"],
                capture_output=True, text=True).stdout.strip()
            check("no se leen datos en el archivo guardado", legible in ("", "0"), legible)
            subprocess.run(["docker", "exec", "helpdesk-api", "rm", "-f", "/tmp/obj.bin"],
                           capture_output=True)

        # ---- la prueba de fuego: restaurarlo ----
        subprocess.run(["docker", "exec", "-i", "helpdesk-postgres", "psql", "-U", "helpdesk",
                        "-d", "postgres", "-q", "-c", f'DROP DATABASE IF EXISTS {base_prueba}',
                        "-c", f'CREATE DATABASE {base_prueba}'], capture_output=True)
        subprocess.run(["docker", "cp", descargado, "helpdesk-postgres:/tmp/prueba.dump"],
                       capture_output=True)
        restaurar = subprocess.run(
            ["docker", "exec", "helpdesk-postgres", "pg_restore", "-U", "helpdesk",
             "-d", base_prueba, "--no-owner", "--no-privileges", "/tmp/prueba.dump"],
            capture_output=True, text=True)
        check("pg_restore acepta el archivo", restaurar.returncode == 0,
              restaurar.stderr.strip()[:150])

        # Las tablas con datos reales deben llegar completas al destino.
        diferencias = []
        for tabla in ("companies", "employees", "assets", "actas", "asset_categories",
                      "digital_assets", "digital_asset_credentials", "users", "saved_signatures"):
            viva = psql("helpdesk", f"select count(*) from {tabla}")
            copia = psql(base_prueba, f"select count(*) from {tabla}")
            if viva != copia:
                diferencias.append(f"{tabla} {viva}≠{copia}")
        check("los datos restaurados coinciden con los vivos", not diferencias,
              ", ".join(diferencias))

        # Un secreto del inventario debe seguir siendo el mismo tras el viaje.
        secreto_vivo = psql("helpdesk",
                            'select coalesce(max("SecretEncrypted"), \'\') from digital_asset_credentials')
        secreto_copia = psql(base_prueba,
                             'select coalesce(max("SecretEncrypted"), \'\') from digital_asset_credentials')
        check("las credenciales cifradas viajan intactas", secreto_vivo == secreto_copia)

        # ---- la interfaz ----
        with sync_playwright() as p:
            navegador = p.chromium.launch(headless=True)
            pg = navegador.new_page(viewport={"width": 1360, "height": 1000})
            pg.goto(WEB, wait_until="networkidle")
            pg.fill("input[type=email]", USUARIO)
            pg.fill("input[type=password]", CLAVE)
            pg.click("button[type=submit]")
            pg.wait_for_selector('nav a[href="/tickets"]', timeout=20000)

            pg.goto(f"{WEB}/configuracion", wait_until="networkidle")
            pestañas = [t.inner_text() for t in pg.get_by_role("tab").all()]
            check("hay una pestaña de respaldos", "Respaldos" in pestañas, str(pestañas))

            pg.get_by_role("tab", name="Respaldos").click()
            pg.wait_for_timeout(1500)
            contenido = pg.content()
            check("la pantalla dice dónde se guarda", "s3://" in contenido or "Local" in contenido)
            check("advierte que hace falta la clave para restaurar", "ENCRYPTION_KEY" in contenido)
            check("el respaldo recién hecho aparece en la lista",
                  (detalle or {}).get("fileName", "\x00") in contenido)
            check("se ofrece descargarlo",
                  pg.get_by_role("button", name="Descargar").count() >= 1)
            navegador.close()
    finally:
        check("la prueba retira lo que creó", limpiar(run_id, tok, base_prueba, descargado))

    return informar()


def limpiar(run_id, tok, base_prueba: str, descargado: str) -> bool:
    ok = True
    if run_id:
        # Se elimina por la API para que también salga del almacén, y luego la fila de la base.
        call("DELETE", f"/backups/{run_id}", None, tok)
        r = subprocess.run(
            ["docker", "exec", "-i", "helpdesk-postgres", "psql", "-U", "helpdesk",
             "-d", "helpdesk", "-v", "ON_ERROR_STOP=1", "-q"],
            input=f"""
            BEGIN;
            DELETE FROM audit_logs WHERE "EntityId" = '{run_id}';
            DELETE FROM backup_runs WHERE "Id" = '{run_id}';
            COMMIT;
            """, capture_output=True, text=True)
        if r.returncode:
            print("  aviso: no se pudo limpiar —", r.stderr.strip()[:160])
            ok = False

    subprocess.run(["docker", "exec", "-i", "helpdesk-postgres", "psql", "-U", "helpdesk",
                    "-d", "postgres", "-q", "-c", f'DROP DATABASE IF EXISTS {base_prueba}'],
                   capture_output=True)
    subprocess.run(["docker", "exec", "helpdesk-postgres", "rm", "-f", "/tmp/prueba.dump"],
                   capture_output=True)
    if os.path.exists(descargado):
        os.remove(descargado)
    return ok


def informar() -> int:
    print()
    for nombre, ok, detalle in resultados:
        print(("  OK   " if ok else "  FALLA") + f"  {nombre}" + (f"  — {detalle}" if detalle and not ok else ""))
    correctas = sum(1 for _, ok, _ in resultados if ok)
    print(f"\n{correctas}/{len(resultados)} correctas")
    return 0 if correctas == len(resultados) else 1


if __name__ == "__main__":
    sys.exit(main())
