"""
Verifica la corrección de un acta por la vía que corresponde a un documento: anularla y emitir otra
que la reemplaza, con las dos enlazadas.

Un acta es un documento numerado, no un registro: no se le editan los equipos. Lo que se comprueba
aquí es que el camino correcto funcione y sea auditable —la serie debe contar sola qué pasó— y que
el vínculo no admita atajos: no se reemplaza un acta viva, ni se reemplaza dos veces la misma.
"""
import json
import os
import subprocess
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

from comun import API, credenciales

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

    tipos = call("GET", "/asset-categories", token=tok)
    categoria = next(c["id"] for c in tipos if c["code"] == "LAP")

    sufijo = str(abs(hash(os.urandom(8))))[:5]
    creados: dict[str, str] = {}

    try:
        persona = call("POST", "/employees", {
            "fullName": f"Persona reemplazo {sufijo}", "position": "Pruebas", "status": "Active"}, tok)["id"]
        creados["persona"] = persona

        equipo_a = call("POST", "/assets", {
            "name": "Equipo A", "categoryId": categoria, "serialNumber": f"REEMA-{sufijo}",
            "condition": "Good", "status": "Available", "currency": "USD"}, tok)["id"]
        equipo_b = call("POST", "/assets", {
            "name": "Equipo B", "categoryId": categoria, "serialNumber": f"REEMB-{sufijo}",
            "condition": "Good", "status": "Available", "currency": "USD"}, tok)["id"]
        creados["equipo_a"], creados["equipo_b"] = equipo_a, equipo_b

        # ---------- Se emite un acta con un equipo de más ----------
        mala = call("POST", "/actas/delivery",
                    {"employeeId": persona, "assetIds": [equipo_a, equipo_b],
                     "observations": "Se coló el equipo B"}, tok)
        creados["mala"] = mala["id"]
        check("se emite el acta con los dos equipos", len(call("GET", f"/actas/{mala['id']}", token=tok)["items"]) == 2)

        # ---------- No se puede reemplazar un acta viva ----------
        r = call("POST", "/actas/delivery",
                 {"employeeId": persona, "assetIds": [equipo_a], "replacesActaId": mala["id"]}, tok)
        check("no se reemplaza un acta que sigue vigente",
              "anulada" in (r or {}).get("detail", "").lower(), str(r)[:140])

        # ---------- Se anula y se reemite sin el equipo sobrante ----------
        call("POST", f"/actas/{mala['id']}/void", {"reason": "Se coló un equipo que no era"}, tok)

        ficha_a = call("GET", f"/assets/{equipo_a}", token=tok)
        check("al anular, los equipos vuelven a estar libres", ficha_a["status"] == "Available", ficha_a["status"])

        buena = call("POST", "/actas/delivery",
                     {"employeeId": persona, "assetIds": [equipo_a],
                      "observations": "Se coló el equipo B", "replacesActaId": mala["id"]}, tok)
        creados["buena"] = buena["id"]
        check("la nueva acta se emite con su propio número",
              buena["number"] != mala["number"], f"{mala['number']} → {buena['number']}")

        detalle_buena = call("GET", f"/actas/{buena['id']}", token=tok)
        check("la nueva trae sólo el equipo correcto", len(detalle_buena["items"]) == 1)
        check("la nueva dice a cuál reemplaza",
              detalle_buena["replacesActaId"] == mala["id"]
              and detalle_buena["replacesActaNumber"] == mala["number"],
              str(detalle_buena["replacesActaNumber"]))

        detalle_mala = call("GET", f"/actas/{mala['id']}", token=tok)
        check("la anulada dice quién la reemplazó",
              detalle_mala["replacedByActaId"] == buena["id"]
              and detalle_mala["replacedByActaNumber"] == buena["number"],
              str(detalle_mala["replacedByActaNumber"]))
        check("la anulada conserva su motivo", "coló" in (detalle_mala["voidReason"] or ""), str(detalle_mala["voidReason"]))

        # ---------- El inventario quedó como debía ----------
        check("el equipo correcto queda asignado",
              call("GET", f"/assets/{equipo_a}", token=tok)["status"] == "Assigned")
        check("el que sobraba quedó libre",
              call("GET", f"/assets/{equipo_b}", token=tok)["status"] == "Available")

        # ---------- Una anulada no se reemplaza dos veces ----------
        r = call("POST", "/actas/delivery",
                 {"employeeId": persona, "assetIds": [equipo_b], "replacesActaId": mala["id"]}, tok)
        check("no se reemplaza dos veces la misma acta",
              "ya fue reemplazada" in (r or {}).get("detail", ""), str(r)[:140])

        # ---------- Los datos que necesita la precarga viajan en el detalle ----------
        check("el detalle expone las partes para poder reemitir",
              detalle_mala["receiverEmployeeId"] == persona, str(detalle_mala["receiverEmployeeId"]))
        check("y la tenencia de cada línea",
              all("assignmentId" in i for i in detalle_mala["items"]))
    finally:
        check("la prueba retira lo que creó", limpiar(creados))

    return informar()


def limpiar(creados: dict[str, str]) -> bool:
    if not creados:
        return True

    ids = lambda *c: ", ".join(f"'{creados[k]}'" for k in c if creados.get(k)) or "NULL"
    actas = ids("mala", "buena")
    equipos = ids("equipo_a", "equipo_b")

    sql = f"""
    BEGIN;
    DELETE FROM acta_items WHERE "ActaId" IN ({actas});
    UPDATE assets SET "CurrentAssignmentId" = NULL WHERE "Id" IN ({equipos});
    DELETE FROM asset_assignments WHERE "AssetId" IN ({equipos});
    DELETE FROM asset_events WHERE "AssetId" IN ({equipos});
    -- El vínculo entre actas es una FK sobre la propia tabla: primero se suelta.
    UPDATE actas SET "ReplacesActaId" = NULL WHERE "Id" IN ({actas});
    DELETE FROM actas WHERE "Id" IN ({actas});
    DELETE FROM assets WHERE "Id" IN ({equipos});
    DELETE FROM employees WHERE "Id" IN ({ids("persona")});
    UPDATE number_sequences ns SET "LastValue" = COALESCE(
      (SELECT MAX(a."Sequence") FROM actas a
       WHERE a."CompanyId" = ns."CompanyId" AND a."Type" = 0), 0)
    WHERE ns."Scope" = 'acta:Delivery';
    UPDATE number_sequences ns SET "LastValue" = COALESCE((
      SELECT MAX(substring(a."AssetTag" from '[0-9]+$')::int)
      FROM assets a JOIN asset_categories ac ON ac."Id" = a."CategoryId"
      WHERE a."CompanyId" = ns."CompanyId" AND 'asset:' || ac."Code" = ns."Scope"
        AND a."AssetTag" ~ '[0-9]+$'), 0)
    WHERE ns."Scope" LIKE 'asset:%';
    COMMIT;
    """
    r = subprocess.run(
        ["docker", "exec", "-i", "helpdesk-postgres",
         "psql", "-U", "helpdesk", "-d", "helpdesk", "-v", "ON_ERROR_STOP=1", "-q"],
        input=sql, capture_output=True, text=True)
    if r.returncode:
        print("  aviso: no se pudo limpiar —", r.stderr.strip()[:200])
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
