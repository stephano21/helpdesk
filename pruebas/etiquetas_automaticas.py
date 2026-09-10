"""
Verifica que las etiquetas internas y los códigos de catálogo los ponga el sistema y no se
puedan teclear: la etiqueta del equipo sale correlativa por empresa y tipo, sigue después de
las que ya existían, y no cambia al editar el equipo.
"""
from __future__ import annotations

import json
import os
import subprocess
import sys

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


def sql(consulta: str) -> str:
    r = subprocess.run(
        ["docker", "exec", "-i", "helpdesk-postgres",
         "psql", "-U", "helpdesk", "-d", "helpdesk", "-tAc", consulta],
        capture_output=True, text=True)
    return r.stdout.strip()


def main() -> int:
    tok = call("POST", "/auth/login", {"email": USUARIO, "password": CLAVE})["accessToken"]
    sufijo = str(abs(hash(os.urandom(8))))[:4]
    empresa = call("GET", "/companies/current", token=tok)
    prefijo_empresa = empresa["code"]

    creados: list[str] = []
    tipo_creado = None

    try:
        # ---- el código del tipo de equipo sale del nombre ----
        nombre_tipo = f"Escáner de prueba {sufijo}"
        r = call("POST", "/asset-categories", {
            "name": nombre_tipo, "requiresSerial": False, "tracksSpecs": False, "isActive": True}, tok)
        tipo_creado = (r or {}).get("id")
        check("el tipo de equipo se crea sin dictar código", tipo_creado is not None, str(r)[:90])
        codigo = (r or {}).get("code")
        check("el código se deriva del nombre", bool(codigo) and codigo.isalnum() and codigo.isupper(),
              str(codigo))

        # ---- la etiqueta la pone el servidor ----
        tipos = call("GET", "/asset-categories", token=tok)
        laptop = next(c for c in tipos if c["code"] == "LAP")
        prefijo = f"{prefijo_empresa}-LAP-"

        # La etiqueta más alta que ya existía: el correlativo debe continuar después de ella.
        previas = [a["assetTag"] for a in call("GET", "/assets?pageSize=200", token=tok)["items"]
                   if a["assetTag"].startswith(prefijo)]
        mayor = max((int(t[len(prefijo):]) for t in previas if t[len(prefijo):].isdigit()), default=0)

        primero = call("POST", "/assets", {
            "name": f"Equipo de prueba A {sufijo}", "categoryId": laptop["id"],
            "serialNumber": f"AUT-A-{sufijo}", "condition": "Good", "status": "Available",
            "currency": "USD"}, tok)["id"]
        creados.append(primero)
        segundo = call("POST", "/assets", {
            "name": f"Equipo de prueba B {sufijo}", "categoryId": laptop["id"],
            "serialNumber": f"AUT-B-{sufijo}", "condition": "Good", "status": "Available",
            "currency": "USD"}, tok)["id"]
        creados.append(segundo)

        tag_a = call("GET", f"/assets/{primero}", token=tok)["assetTag"]
        tag_b = call("GET", f"/assets/{segundo}", token=tok)["assetTag"]

        check("la etiqueta se asigna sin enviarla", tag_a.startswith(prefijo), tag_a)
        check("continúa después de las que ya existían",
              int(tag_a[len(prefijo):]) > mayor, f"{tag_a} vs mayor previa {mayor:04d}")
        check("el correlativo avanza de uno en uno",
              int(tag_b[len(prefijo):]) == int(tag_a[len(prefijo):]) + 1, f"{tag_a} -> {tag_b}")
        check("no se repite ninguna etiqueta en la empresa",
              sql(f"select count(*) from (select \"AssetTag\" from assets where \"CompanyId\"='{empresa['id']}'"
                  f" group by \"AssetTag\" having count(*) > 1) d") == "0")

        # ---- enviarla a mano no sirve de nada ----
        call("POST", "/assets", {
            "assetTag": "XX-HACK-9999", "name": f"Equipo de prueba C {sufijo}",
            "categoryId": laptop["id"], "serialNumber": f"AUT-C-{sufijo}",
            "condition": "Good", "status": "Available", "currency": "USD"}, tok)
        colado = sql("select count(*) from assets where \"AssetTag\" = 'XX-HACK-9999'")
        check("una etiqueta enviada a mano se ignora", colado == "0", f"{colado} coladas")
        forzado = [a for a in call("GET", "/assets?pageSize=200", token=tok)["items"]
                   if a["name"] == f"Equipo de prueba C {sufijo}"]
        if forzado:
            creados.append(forzado[0]["id"])
            check("y ese equipo igual recibe la del sistema", forzado[0]["assetTag"].startswith(prefijo),
                  forzado[0]["assetTag"])

        # ---- editar no la cambia ----
        call("PUT", f"/assets/{primero}", {
            "name": f"Equipo de prueba A {sufijo} (renombrado)", "categoryId": laptop["id"],
            "serialNumber": f"AUT-A-{sufijo}", "condition": "Good", "status": "Available",
            "currency": "USD"}, tok)
        check("editar el equipo no altera su etiqueta",
              call("GET", f"/assets/{primero}", token=tok)["assetTag"] == tag_a)

        # ---- renombrar el tipo no toca el código ya impreso ----
        call("PUT", f"/asset-categories/{tipo_creado}", {
            "name": f"Escáner renombrado {sufijo}", "requiresSerial": False,
            "tracksSpecs": False, "isActive": True}, tok)
        tipos = call("GET", "/asset-categories", token=tok)
        check("renombrar el tipo no cambia su código",
              next(c["code"] for c in tipos if c["id"] == tipo_creado) == codigo)

        with sync_playwright() as p:
            navegador = p.chromium.launch(headless=True)
            pg = navegador.new_page(viewport={"width": 1360, "height": 1000})
            pg.goto(WEB, wait_until="networkidle")
            pg.fill("input[type=email]", USUARIO)
            pg.fill("input[type=password]", CLAVE)
            pg.click("button[type=submit]")
            pg.wait_for_selector('nav a[href="/tickets"]', timeout=20000)

            pg.goto(f"{WEB}/equipos", wait_until="networkidle")
            pg.get_by_role("button", name="Registrar equipo").click()
            pg.wait_for_timeout(800)
            check("el formulario de equipo ya no pide la etiqueta",
                  "Etiqueta interna" not in pg.content())

            pg.keyboard.press("Escape")
            pg.goto(f"{WEB}/configuracion", wait_until="networkidle")
            pg.get_by_role("tab", name="Tipos de equipo").click()
            pg.wait_for_timeout(900)
            pg.get_by_role("button", name="Nuevo tipo").first.click()
            pg.wait_for_timeout(800)
            dialogo = pg.locator("form").last.inner_text()
            check("el formulario de tipo ya no pide el código", "Código" not in dialogo,
                  dialogo[:80].replace("\n", " "))
            navegador.close()
    finally:
        check("la prueba retira lo que creó", limpiar(creados, tipo_creado, sufijo))

    return informar()


def limpiar(assets: list[str], tipo: str | None, sufijo: str) -> bool:
    ids = "','".join(assets) if assets else "00000000-0000-0000-0000-000000000000"
    consulta = f"""
    BEGIN;
    DELETE FROM asset_events WHERE "AssetId" IN ('{ids}');
    DELETE FROM assets WHERE "Id" IN ('{ids}');
    DELETE FROM asset_categories WHERE "Id" = '{tipo or "00000000-0000-0000-0000-000000000000"}';
    -- Las etiquetas consumidas devuelven su contador al mayor que siga existiendo, para que la
    -- prueba no deje huecos en la numeración real.
    UPDATE number_sequences ns SET "LastValue" = COALESCE((
      SELECT MAX(substring(a."AssetTag" from '[0-9]+$')::int)
      FROM assets a JOIN asset_categories ac ON ac."Id" = a."CategoryId"
      WHERE a."CompanyId" = ns."CompanyId"
        AND 'asset:' || ac."Code" = ns."Scope"
        AND a."AssetTag" ~ '[0-9]+$'), 0)
    WHERE ns."Scope" LIKE 'asset:%';
    COMMIT;
    """
    r = subprocess.run(
        ["docker", "exec", "-i", "helpdesk-postgres",
         "psql", "-U", "helpdesk", "-d", "helpdesk", "-v", "ON_ERROR_STOP=1", "-q"],
        input=consulta, capture_output=True, text=True)
    if r.returncode:
        print("  aviso: no se pudo limpiar —", r.stderr.strip()[:200])
        return False
    return True


def informar() -> int:
    print()
    for nombre, ok, detalle in resultados:
        print(("  OK   " if ok else "  FALLA") + f"  {nombre}" + (f"  — {detalle}" if detalle and not ok else ""))
    correctas = sum(1 for _, ok, _ in resultados if ok)
    print(f"\n{correctas}/{len(resultados)} correctas")
    return 0 if correctas == len(resultados) else 1


if __name__ == "__main__":
    sys.exit(main())
