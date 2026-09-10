"""
Verifica que en el inventario digital «eliminar» sea inactivar: la fila se queda en la base,
deja de listarse y se puede restaurar la rama entera con sus credenciales.
Antes era un DELETE con cascada y no había vuelta atrás.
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


def sql(consulta: str) -> str:
    r = subprocess.run(
        ["docker", "exec", "-i", "helpdesk-postgres",
         "psql", "-U", "helpdesk", "-d", "helpdesk", "-tAc", consulta],
        capture_output=True, text=True)
    return r.stdout.strip()


def main() -> int:
    tok = call("POST", "/auth/login", {"email": USUARIO, "password": CLAVE})["accessToken"]
    sufijo = str(abs(hash(os.urandom(8))))[:4]

    tipos = call("GET", "/digital-asset-types", token=tok)
    contenedor = next(t["id"] for t in tipos if t["isContainer"])
    hoja = next(t["id"] for t in tipos if not t["isContainer"])

    raiz = call("POST", "/digital-assets", {
        "name": f"Cuenta de prueba {sufijo}", "typeId": contenedor, "environment": "NotApplicable",
        "currency": "USD", "billingCycle": "None"}, tok)["id"]
    hijo = call("POST", "/digital-assets", {
        "name": f"Sitio de prueba {sufijo}", "typeId": hoja, "parentId": raiz,
        "environment": "Production", "currency": "USD", "billingCycle": "None"}, tok)["id"]
    cred = call("POST", f"/digital-assets/{hijo}/credentials", {
        "label": f"Acceso de prueba {sufijo}", "kind": "UserPassword",
        "username": "prueba", "secret": "Secreto.De.Prueba.2026"}, tok)["id"]

    try:
        # Una rama no se inactiva sin confirmar: el aviso evita llevarse lo que cuelga por error.
        r = call("DELETE", f"/digital-assets/{raiz}", token=tok)
        check("avisa antes de inactivar una rama", "detail" in (r or {}) and "1 descendiente" in r["detail"],
              str(r)[:100])

        call("DELETE", f"/digital-assets/{raiz}?confirmBranch=true", token=tok)

        check("el nodo raíz sigue en la base", sql(f"select count(*) from digital_assets where \"Id\"='{raiz}'") == "1")
        check("el nodo hijo sigue en la base", sql(f"select count(*) from digital_assets where \"Id\"='{hijo}'") == "1")
        check("la credencial sigue en la base", sql(f"select count(*) from digital_asset_credentials where \"Id\"='{cred}'") == "1")
        check("el secreto cifrado se conserva",
              len(sql(f"select \"SecretEncrypted\" from digital_asset_credentials where \"Id\"='{cred}'")) > 10)

        marcados = sql(f"select count(*) from digital_assets where \"Id\" in ('{raiz}','{hijo}') and \"DeletedAt\" is not null")
        check("los dos nodos quedan marcados como inactivos", marcados == "2", marcados)
        check("la credencial también queda marcada",
              sql(f"select count(*) from digital_asset_credentials where \"Id\"='{cred}' and \"DeletedAt\" is not null") == "1")

        arbol = call("GET", "/digital-assets", token=tok)
        check("el árbol ya no los muestra", all(n["id"] not in (raiz, hijo) for n in arbol))
        codigo = subprocess.run(
            ["curl", "-s", "-o", "/dev/null", "-w", "%{http_code}",
             "-H", f"Authorization: Bearer {tok}", f"{API}/digital-assets/{raiz}"],
            capture_output=True, text=True).stdout
        check("el nodo inactivo ya no se puede abrir", codigo == "404", codigo)

        papelera = call("GET", "/digital-assets/deleted", token=tok)
        en_papelera = [n for n in papelera["nodes"] if n["id"] == raiz]
        check("la raíz aparece en la papelera", len(en_papelera) == 1)
        check("el hijo se marca como arrastrado por la rama",
              any(n["id"] == hijo and n["parentAlsoDeleted"] for n in papelera["nodes"]))
        check("la papelera cuenta las credenciales de la rama",
              en_papelera and en_papelera[0]["credentials"] == 1)

        r = call("POST", f"/digital-assets/{raiz}/restore", token=tok)
        check("restaurar devuelve la rama completa", r and r.get("restoredNodes") == 2, str(r)[:90])
        check("y también su credencial", r and r.get("restoredCredentials") == 1)

        arbol = call("GET", "/digital-assets", token=tok)
        check("el árbol vuelve a mostrarlos", sum(1 for n in arbol if n["id"] in (raiz, hijo)) == 2)
        detalle = call("GET", f"/digital-assets/{hijo}", token=tok)
        check("la credencial vuelve con el nodo", len(detalle["credentials"]) == 1)

        # La credencial suelta se inactiva y se restaura sin tocar su nodo.
        call("DELETE", f"/digital-assets/credentials/{cred}", token=tok)
        detalle = call("GET", f"/digital-assets/{hijo}", token=tok)
        check("la credencial inactivada deja de listarse", len(detalle["credentials"]) == 0)
        check("pero sigue en la base", sql(f"select count(*) from digital_asset_credentials where \"Id\"='{cred}'") == "1")

        papelera = call("GET", "/digital-assets/deleted", token=tok)
        check("aparece en la papelera de credenciales",
              any(c["id"] == cred for c in papelera["credentials"]))

        with sync_playwright() as p:
            navegador = p.chromium.launch(headless=True)
            pg = navegador.new_page(viewport={"width": 1360, "height": 1000})
            pg.goto(WEB, wait_until="networkidle")
            pg.fill("input[type=email]", USUARIO)
            pg.fill("input[type=password]", CLAVE)
            pg.click("button[type=submit]")
            pg.wait_for_selector('nav a[href="/tickets"]', timeout=20000)

            pg.goto(f"{WEB}/inventario-digital", wait_until="networkidle")
            pg.get_by_role("button", name="Papelera").click()
            pg.wait_for_timeout(1500)
            check("la papelera lista la credencial retirada", f"Acceso de prueba {sufijo}" in pg.content())

            pg.get_by_role("button", name="Restaurar").first.click()
            pg.wait_for_timeout(1800)
            check("se restaura desde la interfaz",
                  f"Acceso de prueba {sufijo}" not in pg.content())
            navegador.close()

        detalle = call("GET", f"/digital-assets/{hijo}", token=tok)
        check("la credencial vuelve a estar disponible", len(detalle["credentials"]) == 1)
        revelado = call("POST", f"/digital-assets/credentials/{cred}/reveal", None, tok)
        check("y su secreto se sigue pudiendo leer",
              (revelado or {}).get("secret") == "Secreto.De.Prueba.2026")
    finally:
        check("la prueba retira lo que creó", limpiar(raiz, hijo, cred))

    return informar()


def limpiar(raiz: str, hijo: str, cred: str) -> bool:
    consulta = f"""
    BEGIN;
    DELETE FROM digital_asset_credentials WHERE "Id" = '{cred}';
    DELETE FROM digital_assets WHERE "Id" IN ('{hijo}', '{raiz}');
    DELETE FROM audit_logs WHERE "EntityId" IN ('{raiz}', '{hijo}', '{cred}');
    COMMIT;
    """
    r = subprocess.run(
        ["docker", "exec", "-i", "helpdesk-postgres",
         "psql", "-U", "helpdesk", "-d", "helpdesk", "-v", "ON_ERROR_STOP=1", "-q"],
        input=consulta, capture_output=True, text=True)
    if r.returncode:
        print("  aviso: no se pudo limpiar —", r.stderr.strip()[:160])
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
