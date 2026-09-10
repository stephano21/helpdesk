"""
Verifica el inventario digital: árbol por profundidad, búsqueda que devuelve la ruta y
credenciales cifradas que sólo se revelan pidiéndolas.

Crea su propio árbol de prueba y lo retira al terminar.
"""
import json
import os
import random
import subprocess
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

from playwright.sync_api import sync_playwright

from comun import API, WEB, credenciales

USUARIO, CLAVE = credenciales()

MARCA = f"PRB{random.randint(1000, 9999)}"
SECRETO = "Clave-De-Prueba-No-Real-2026"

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
    tipos = {t["code"]: t["id"] for t in call("GET", "/digital-asset-types", token=tok)}

    def nodo(nombre, tipo, padre=None, **extra):
        r = call("POST", "/digital-assets",
                 {"name": nombre, "typeId": tipos[tipo], "parentId": padre, **extra}, tok)
        return r["id"]

    # Árbol mínimo que reproduce la pregunta real: ¿en qué cuenta y región vive este sitio?
    cuenta = nodo(f"Nube {MARCA}", "CTA", identifier=f"cta-{MARCA}", provider="Proveedor")
    region = nodo(f"región-{MARCA}", "REG", cuenta, identifier=f"reg-{MARCA}")
    servidor = nodo(f"srv-{MARCA}", "SRV", region, identifier=f"i-{MARCA}")
    sitio = nodo(f"sitio{MARCA}.example", "WEB", servidor, url=f"https://sitio{MARCA}.example",
                 environment="Production")
    creados = [cuenta, region, servidor, sitio]

    try:
        detalle = call("GET", f"/digital-assets/{sitio}", token=tok)
        check("la ruta dice dónde vive el sitio",
              detalle["path"].count("/") == 3 and f"Nube {MARCA}" in detalle["path"], detalle["path"])
        check("las migas de pan traen los tres niveles", len(detalle["breadcrumb"]) == 3)

        r = call("GET", f"/digital-assets/search?q={MARCA}", token=tok)
        check("la búsqueda encuentra toda la rama", len(r) == 4, f"{len(r)} resultados")

        # Sin tildes ni mayúsculas.
        r = call("GET", "/digital-assets/search?q=REGION", token=tok)
        check("busca ignorando mayúsculas y tildes", any(MARCA in x["name"] for x in r))

        # Mover recalcula la rama.
        call("POST", f"/digital-assets/{sitio}/move", {"parentId": region}, tok)
        movido = call("GET", f"/digital-assets/{sitio}", token=tok)
        check("mover recalcula la ruta", f"srv-{MARCA}" not in movido["path"], movido["path"])

        r = call("POST", f"/digital-assets/{cuenta}/move", {"parentId": sitio}, tok)
        check("no deja mover un nodo dentro de su propia rama", "detail" in (r or {}))

        # Credenciales.
        cred = call("POST", f"/digital-assets/{cuenta}/credentials", {
            "label": f"Consola {MARCA}", "kind": "UserPassword",
            "username": "usuario@prueba", "secret": SECRETO}, tok)["id"]

        listado = call("GET", f"/digital-assets/{cuenta}", token=tok)
        check("el listado no expone el secreto", SECRETO not in json.dumps(listado))

        revelada = call("POST", f"/digital-assets/credentials/{cred}/reveal", {}, tok)
        check("al pedirla devuelve el secreto", revelada.get("secret") == SECRETO)

        registro = call("GET", "/digital-assets/credentials/reveals?limit=5", token=tok)
        check("la consulta queda registrada",
              any(f"Consola {MARCA}" in (x.get("data") or "") for x in registro))

        with sync_playwright() as p:
            navegador = p.chromium.launch(headless=True)
            pg = navegador.new_page(viewport={"width": 1440, "height": 1000})
            pg.goto(WEB, wait_until="networkidle")
            pg.fill("input[type=email]", USUARIO)
            pg.fill("input[type=password]", CLAVE)
            pg.click("button[type=submit]")
            pg.wait_for_selector('nav a[href="/tickets"]', timeout=20000)

            pg.goto(f"{WEB}/inventario-digital", wait_until="networkidle")
            pg.wait_for_timeout(1500)
            check("el árbol muestra la cuenta creada", f"Nube {MARCA}" in pg.content())

            pg.get_by_label("Buscar en el inventario digital").fill(MARCA)
            pg.wait_for_timeout(1400)
            check("la búsqueda de la interfaz devuelve la rama",
                  pg.locator("li button").count() >= 4)
            navegador.close()
    finally:
        check("la prueba retira su árbol", limpiar(creados))

    return informar()


def limpiar(ids: list[str]) -> bool:
    """Borra de raíz: al eliminar la cuenta, la base arrastra su rama y sus credenciales."""
    lista = ", ".join(f"'{i}'" for i in ids)
    sql = f"""
    BEGIN;
    DELETE FROM digital_asset_credentials WHERE "AssetId" IN ({lista});
    DELETE FROM digital_assets WHERE "Id" IN ({lista});
    DELETE FROM audit_logs
     WHERE "Action" = 'credential.reveal' AND "Data"::text LIKE '%{MARCA}%';
    COMMIT;
    """
    r = subprocess.run(
        ["docker", "exec", "-i", "helpdesk-postgres",
         "psql", "-U", "helpdesk", "-d", "helpdesk", "-v", "ON_ERROR_STOP=1", "-q"],
        input=sql, capture_output=True, text=True)
    if r.returncode:
        print("  aviso: no se pudo limpiar —", r.stderr.strip()[:160])
    return r.returncode == 0


def informar() -> int:
    print()
    for nombre, ok, detalle in resultados:
        print(("  OK   " if ok else "  FALLA") + f"  {nombre}" + (f"  — {detalle}" if detalle and not ok else ""))
    correctas = sum(1 for _, ok, _ in resultados if ok)
    print(f"\n{correctas}/{len(resultados)} correctas")
    return 0 if correctas == len(resultados) else 1


if __name__ == "__main__":
    sys.exit(main())
