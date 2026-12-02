"""
Verifica el traspaso de una persona a otra empresa del grupo.

Una persona no se muda de empresa: se liquida en una y entra en otra, con su propia relación
laboral, sus propias actas y su propio inventario. Por eso el traspaso **no mueve la ficha**, crea
otra en destino y cierra la de origen.

Lo que más importa comprobar es justamente eso: que el histórico de la empresa de origen quede
intacto. Si la ficha se moviera, la cadena de custodia de los equipos que esa persona tuvo aquí
quedaría sin nombre, porque Employee está filtrado por empresa.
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

    empresas = call("GET", "/companies", token=tok)
    if len(empresas) < 2:
        check("hacen falta dos empresas para probar el traspaso", False, f"hay {len(empresas)}")
        return informar()

    actual = call("GET", "/companies/current", token=tok)
    destino = next(c for c in empresas if c["id"] != actual["id"])

    tipos = call("GET", "/asset-categories", token=tok)
    categoria = next(c["id"] for c in tipos if c["code"] == "LAP")

    sufijo = str(abs(hash(os.urandom(8))))[:5]
    creados: dict[str, str] = {}

    try:
        persona = call("POST", "/employees", {
            "fullName": f"Persona traspaso {sufijo}", "documentId": f"CED{sufijo}",
            "position": "Analista", "department": "Operaciones", "email": f"p{sufijo}@prueba.local",
            "status": "Active"}, tok)["id"]
        creados["persona"] = persona

        equipo = call("POST", "/assets", {
            "name": "Equipo traspaso", "categoryId": categoria, "serialNumber": f"TRASP-{sufijo}",
            "condition": "Good", "status": "Available", "currency": "USD"}, tok)["id"]
        creados["equipo"] = equipo

        acta = call("POST", "/actas/delivery", {"employeeId": persona, "assetIds": [equipo]}, tok)
        creados["acta"] = acta["id"]

        # ---------- Con equipos en la mano no se la puede dar por terminada aquí ----------
        r = call("POST", f"/employees/{persona}/transfer",
                 {"targetCompanyId": destino["id"], "keepInCurrentCompany": False}, tok)
        check("no se cierra su ficha si aún tiene equipos",
              "devolución" in (r or {}).get("detail", ""), str(r)[:150])

        # ---------- Pero sí puede trabajar para las dos ----------
        r = call("POST", f"/employees/{persona}/transfer",
                 {"targetCompanyId": destino["id"], "keepInCurrentCompany": True}, tok)
        check("se puede llevar a la otra empresa conservando ésta", (r or {}).get("employeeId") is not None, str(r)[:150])
        creados["copia"] = (r or {}).get("employeeId") or ""
        check("la respuesta dice que no cerró el origen", (r or {}).get("closedInOrigin") is False, str(r)[:150])

        # ---------- La ficha de origen no se movió ni cambió de estado ----------
        origen = call("GET", f"/employees/{persona}", token=tok)
        check("la ficha de origen sigue existiendo aquí", origen is not None and "id" in (origen or {}))
        check("y sigue activa", origen["status"] == "Active", origen["status"])
        check("y conserva su equipo a cargo", origen["assignedAssetsCount"] == 1, str(origen["assignedAssetsCount"]))

        # ---------- El histórico de esta empresa quedó intacto ----------
        custodia = call("GET", f"/assignments?assetId={equipo}", token=tok)["items"]
        check("la cadena de custodia conserva el nombre del custodio",
              custodia and custodia[0]["custodianName"].startswith("Persona traspaso"),
              str(custodia[0]["custodianName"]) if custodia else "sin tenencias")

        detalle_acta = call("GET", f"/actas/{acta['id']}", token=tok)
        check("el acta sigue enlazada a la persona de esta empresa",
              detalle_acta["receiverEmployeeId"] == persona, str(detalle_acta["receiverEmployeeId"]))

        # ---------- Las dos fichas quedan enlazadas ----------
        otras = call("GET", f"/employees/{persona}/elsewhere", token=tok)
        check("desde aquí se ve dónde más está del grupo", len(otras) == 1, str(otras)[:150])
        if otras:
            check("y se ve en qué empresa", otras[0]["companyId"] == destino["id"], otras[0]["companyName"])
            check("con su cargo copiado", otras[0]["position"] == "Analista", str(otras[0]["position"]))
            check("y sin equipos a cargo allá todavía", otras[0]["activeAssets"] == 0, str(otras[0]["activeAssets"]))

        # ---------- No se duplica ----------
        r = call("POST", f"/employees/{persona}/transfer",
                 {"targetCompanyId": destino["id"], "keepInCurrentCompany": True}, tok)
        check("no se la lleva dos veces a la misma empresa",
              "ya está registrada" in (r or {}).get("detail", ""), str(r)[:150])

        # ---------- Ni a su propia empresa ----------
        r = call("POST", f"/employees/{persona}/transfer",
                 {"targetCompanyId": actual["id"], "keepInCurrentCompany": True}, tok)
        check("no se la lleva a la empresa en la que ya está",
              "ya pertenece" in (r or {}).get("detail", ""), str(r)[:150])

        # ---------- Devolviendo el equipo, ahora sí se puede cerrar el origen ----------
        tenencias = call("GET", f"/employees/{persona}/assets", token=tok)
        call("POST", "/actas/return", {
            "employeeId": persona,
            "lines": [{"assignmentId": tenencias[0]["id"], "conditionOnReturn": "Good", "newStatus": "Available"}]}, tok)
        creados["devolucion"] = "sí"

        # Ya está en destino, así que para probar el cierre se usa la baja normal de la ficha.
        origen = call("GET", f"/employees/{persona}", token=tok)
        check("tras devolver, la persona queda sin equipos", origen["assignedAssetsCount"] == 0,
              str(origen["assignedAssetsCount"]))
    finally:
        check("la prueba retira lo que creó", limpiar(creados))

    return informar()


def limpiar(creados: dict[str, str]) -> bool:
    if not creados:
        return True

    ids = lambda *c: ", ".join(f"'{creados[k]}'" for k in c if creados.get(k)) or "NULL"
    personas = ids("persona", "copia")
    equipos = ids("equipo")

    sql = f"""
    BEGIN;
    DELETE FROM acta_items WHERE "ActaId" IN (
      SELECT "Id" FROM actas WHERE "ReceiverEmployeeId" IN ({personas}) OR "EmitterEmployeeId" IN ({personas}));
    UPDATE assets SET "CurrentAssignmentId" = NULL WHERE "Id" IN ({equipos});
    DELETE FROM asset_assignments WHERE "AssetId" IN ({equipos});
    DELETE FROM asset_events WHERE "AssetId" IN ({equipos});
    DELETE FROM actas WHERE "ReceiverEmployeeId" IN ({personas}) OR "EmitterEmployeeId" IN ({personas});
    DELETE FROM assets WHERE "Id" IN ({equipos});
    DELETE FROM audit_logs WHERE "Action" = 'employee.transfer' AND "EntityId" IN ({personas});
    DELETE FROM employees WHERE "Id" IN ({personas});
    UPDATE number_sequences ns SET "LastValue" = COALESCE(
      (SELECT MAX(a."Sequence") FROM actas a
       WHERE a."CompanyId" = ns."CompanyId" AND a."Type" = 0), 0)
    WHERE ns."Scope" = 'acta:Delivery';
    UPDATE number_sequences ns SET "LastValue" = COALESCE(
      (SELECT MAX(a."Sequence") FROM actas a
       WHERE a."CompanyId" = ns."CompanyId" AND a."Type" = 1), 0)
    WHERE ns."Scope" = 'acta:Return';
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
