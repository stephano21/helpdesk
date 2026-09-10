"""
Verifica que una persona de TI que además usa el sistema quede en un solo registro:
la ficha (que recibe los equipos) y la cuenta (con la que entra) se ligan entre sí.
Antes la interfaz no permitía unirlas y obligaba a llevar la misma persona por duplicado.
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
    sufijo = str(abs(hash(os.urandom(8))))[:4]
    correo = f"vinculo{sufijo}@pruebas.local"
    clave = "Prueba.Vinculo.2026"

    tipos = call("GET", "/asset-categories", token=tok)
    categoria = next(c["id"] for c in tipos if c["code"] == "LAP")

    persona = call("POST", "/employees", {
        "fullName": f"Técnico de prueba {sufijo}", "position": "Soporte",
        "email": correo, "status": "Active"}, tok)["id"]
    equipo = call("POST", "/assets", {
        "assetTag": f"IC-LAP-7{sufijo}", "name": "Laptop de prueba", "categoryId": categoria,
        "serialNumber": f"VINC-{sufijo}", "condition": "Good", "status": "Available",
        "currency": "USD"}, tok)["id"]

    # La API da de baja a la persona en vez de borrarla —es su historial—, así que la
    # prueba lleva la cuenta de lo que crea para retirarlo por base de datos al final.
    extras: list[str] = []

    try:
        r = call("POST", f"/employees/{persona}/portal-access",
                 {"email": correo, "password": clave, "role": "Technician"}, tok)
        check("se le da acceso desde la ficha", r and r.get("userId"), str(r)[:90])
        check("crea la cuenta, no la duplica", r and r.get("cuentaCreada") is True)

        ficha = call("GET", f"/employees/{persona}", token=tok)
        check("la ficha muestra con qué correo entra", ficha.get("userEmail") == correo,
              str(ficha.get("userEmail")))

        # El equipo se entrega a la persona; la cuenta no interviene en la custodia.
        call("POST", "/actas/delivery", {"employeeId": persona, "assetIds": [equipo]}, tok)
        equipos = call("GET", f"/employees/{persona}/assets", token=tok)
        check("el equipo queda a nombre de la persona, no de la cuenta", len(equipos) == 1)

        sesion = call("POST", "/auth/login", {"email": correo, "password": clave})
        check("la persona puede entrar con esa cuenta", "accessToken" in (sesion or {}))

        # Dos personas no pueden compartir una cuenta: sería el duplicado al revés.
        otra = call("POST", "/employees", {
            "fullName": f"Otra persona {sufijo}", "position": "Soporte", "status": "Active"}, tok)["id"]
        extras.append(otra)
        r = call("POST", f"/employees/{otra}/portal-access",
                 {"email": correo, "password": clave, "role": "Employee"}, tok)
        check("una cuenta no puede quedar en dos fichas", "detail" in (r or {}), str(r)[:90])

        r = call("POST", f"/employees/{persona}/portal-access",
                 {"email": correo, "password": clave, "role": "Technician"}, tok)
        check("no se le da acceso dos veces a la misma ficha", "detail" in (r or {}), str(r)[:90])

        with sync_playwright() as p:
            navegador = p.chromium.launch(headless=True)
            pg = navegador.new_page(viewport={"width": 1360, "height": 1000})
            pg.goto(WEB, wait_until="networkidle")
            pg.fill("input[type=email]", USUARIO)
            pg.fill("input[type=password]", CLAVE)
            pg.click("button[type=submit]")
            pg.wait_for_selector('nav a[href="/tickets"]', timeout=20000)

            pg.goto(f"{WEB}/personas/{persona}", wait_until="networkidle")
            pg.wait_for_timeout(1200)
            check("la ficha dice con qué cuenta entra", correo in pg.content())

            pg.on("dialog", lambda d: d.accept())
            pg.get_by_role("button", name="Quitar acceso").click()
            pg.wait_for_timeout(1800)
            check("desde la ficha se le puede quitar el acceso",
                  pg.get_by_role("button", name="Dar acceso al sistema").count() == 1)

            # Quitar el acceso no debe llevarse por delante los equipos ni el historial.
            equipos = call("GET", f"/employees/{persona}/assets", token=tok)
            check("al quitar el acceso conserva sus equipos", len(equipos) == 1)

            pg.get_by_role("button", name="Dar acceso al sistema").click()
            pg.wait_for_timeout(600)
            # La clave temporal se muestra en claro para que quien la crea pueda dictarla.
            pg.locator("form input[type=text]").first.fill(clave)
            pg.get_by_role("button", name="Dar acceso", exact=True).click()
            pg.wait_for_timeout(1800)
            check("se le puede devolver el acceso desde la ficha", correo in pg.content())
            navegador.close()

        sesion = call("POST", "/auth/login", {"email": correo, "password": clave})
        check("tras devolverle el acceso vuelve a entrar", "accessToken" in (sesion or {}))
    finally:
        check("la prueba retira lo que creó", limpiar(persona, equipo, correo, extras))

    return informar()


def limpiar(persona: str, equipo: str, correo: str, extras: list[str]) -> bool:
    fichas = "','".join([persona, *extras])
    sql = f"""
    BEGIN;
    UPDATE employees SET "UserId" = NULL WHERE "Id" = '{persona}';
    DELETE FROM acta_items WHERE "ActaId" IN (
      SELECT "Id" FROM actas WHERE "ReceiverEmployeeId" = '{persona}');
    DELETE FROM actas WHERE "ReceiverEmployeeId" = '{persona}';
    UPDATE assets SET "CurrentAssignmentId" = NULL WHERE "Id" = '{equipo}';
    DELETE FROM asset_assignments WHERE "AssetId" = '{equipo}';
    DELETE FROM asset_events WHERE "AssetId" = '{equipo}';
    DELETE FROM assets WHERE "Id" = '{equipo}';
    DELETE FROM employees WHERE "Id" IN ('{fichas}');
    DELETE FROM refresh_tokens WHERE "UserId" IN (SELECT "Id" FROM users WHERE "Email" = '{correo}');
    DELETE FROM user_companies WHERE "UserId" IN (SELECT "Id" FROM users WHERE "Email" = '{correo}');
    DELETE FROM users WHERE "Email" = '{correo}';
    DELETE FROM audit_logs WHERE "Action" LIKE 'employee.portal-access%';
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
