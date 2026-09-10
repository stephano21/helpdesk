"""
Verifica que se pueda quitar la firma de una sola parte del acta, dejando la otra intacta.
Firmar en el lado equivocado es un error frecuente y descartar ambas firmas obligaría a
que quien firmó bien lo volviera a hacer.
"""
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


def main() -> int:
    tok = call("POST", "/auth/login", {"email": USUARIO, "password": CLAVE})["accessToken"]

    # La prueba levanta su propio caso y lo retira al final: no debe tocar actas reales,
    # porque firmar y desfirmar sobre una existente alteraría un documento válido.
    tipos = call("GET", "/asset-categories", token=tok)
    categoria = next(c["id"] for c in tipos if c["code"] == "LAP")

    sufijo = str(abs(hash(os.urandom(8))))[:4]
    empleado = call("POST", "/employees", {
        "fullName": f"Persona de prueba {sufijo}", "position": "Pruebas", "status": "Active"}, tok)["id"]
    equipo = call("POST", "/assets", {
        "assetTag": f"IC-LAP-8{sufijo}", "name": "Equipo de prueba", "categoryId": categoria,
        "serialNumber": f"PRUEBA-{sufijo}", "condition": "Good", "status": "Available",
        "currency": "USD"}, tok)["id"]

    firmas = call("GET", "/signatures", token=tok)
    if not firmas:
        check("hay una firma guardada para probar", False)
        return informar()

    creada = call("POST", "/actas/delivery", {"employeeId": empleado, "assetIds": [equipo]}, tok)
    acta_id = creada["id"]

    try:
        # Firmar ambos lados reproduce el escenario del error.
        for emisor in (True, False):
            call("POST", f"/actas/{acta_id}/sign",
                 {"isEmitter": emisor, "savedSignatureId": firmas[0]["id"]}, tok)

        detalle = call("GET", f"/actas/{acta_id}", token=tok)
        check("el acta queda firmada por ambas partes",
              detalle["emitterSignedAt"] and detalle["receiverSignedAt"])

        call("DELETE", f"/actas/{acta_id}/sign?isEmitter=false", token=tok)
        detalle = call("GET", f"/actas/{acta_id}", token=tok)
        check("la firma del receptor se quitó", detalle["receiverSignedAt"] is None)
        check("la del emisor sigue intacta", detalle["emitterSignedAt"] is not None)
        check("el acta vuelve a estado Emitida", detalle["status"] == "Issued", detalle["status"])

        r = call("DELETE", f"/actas/{acta_id}/sign?isEmitter=false", token=tok)
        check("quitar una firma inexistente avisa", "detail" in (r or {}), str(r)[:80])

        with sync_playwright() as p:
            navegador = p.chromium.launch(headless=True)
            pg = navegador.new_page(viewport={"width": 1360, "height": 1000})
            pg.goto(WEB, wait_until="networkidle")
            pg.fill("input[type=email]", USUARIO)
            pg.fill("input[type=password]", CLAVE)
            pg.click("button[type=submit]")
            pg.wait_for_selector('nav a[href="/tickets"]', timeout=20000)

            pg.goto(f"{WEB}/actas/{acta_id}", wait_until="networkidle")
            pg.wait_for_timeout(1500)
            botones = pg.get_by_role("button", name="Quitar firma")
            check("la interfaz ofrece quitar la firma que queda", botones.count() == 1,
                  f"{botones.count()} botones")

            botones.first.click()
            pg.wait_for_timeout(2200)
            check("al quitarla desde la interfaz desaparece el botón",
                  pg.get_by_role("button", name="Quitar firma").count() == 0)
            check("ambas partes quedan sin firmar", pg.content().count("Sin firmar") == 2)
            navegador.close()
    finally:
        # Las actas no se borran por la API —son documentos, no registros desechables—, así que
        # la limpieza de la prueba se hace por base de datos y devuelve el correlativo a su sitio.
        check("la prueba retira lo que creó", limpiar(acta_id, empleado, equipo))

    return informar()


def limpiar(acta_id: str, empleado: str, equipo: str) -> bool:
    """Borra el caso de prueba y restituye el correlativo de actas."""
    sql = f"""
    BEGIN;
    DELETE FROM acta_items WHERE "ActaId" = '{acta_id}';
    UPDATE assets SET "CurrentAssignmentId" = NULL WHERE "Id" = '{equipo}';
    DELETE FROM asset_assignments WHERE "AssetId" = '{equipo}';
    DELETE FROM asset_events WHERE "AssetId" = '{equipo}';
    DELETE FROM actas WHERE "Id" = '{acta_id}';
    DELETE FROM assets WHERE "Id" = '{equipo}';
    DELETE FROM employees WHERE "Id" = '{empleado}';
    DELETE FROM audit_logs WHERE "Action" = 'acta.signature.remove';
    UPDATE number_sequences ns SET "LastValue" = COALESCE(
      (SELECT MAX(a."Sequence") FROM actas a
       WHERE a."CompanyId" = ns."CompanyId" AND a."Type" = 0), 0)
    WHERE ns."Scope" = 'acta:Delivery';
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
        input=sql, capture_output=True, text=True)
    if r.returncode:
        print("  aviso: no se pudo limpiar —", r.stderr.strip()[:160])
        return False

    # Borrar filas por SQL no toca el almacén; el PDF del acta quedaría sin dueño.
    raiz = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..")
    subprocess.run([os.path.join(raiz, "limpiar-huerfanos.sh"), "--aplicar"],
                   capture_output=True, cwd=raiz)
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
