"""
Verifica la edición de un equipo desde su ficha, estado incluido.

El estado viaja en el mismo formulario que el resto de la ficha, pero no puede saltarse la
custodia: Asignado y En servicio sólo los ponen y los quitan las actas y la puesta en servicio.
Tampoco puede una edición dejar dos equipos con la misma serie ni borrar datos que el formulario
no muestra, como la MAC.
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
    """Devuelve (código HTTP, cuerpo)."""
    cmd = ["curl", "-s", "-w", "\n%{http_code}", "-X", metodo, f"{API}{ruta}"]
    if token:
        cmd += ["-H", f"Authorization: Bearer {token}"]
    if cuerpo is not None:
        cmd += ["-H", "Content-Type: application/json", "-d", json.dumps(cuerpo)]
    salida = subprocess.run(cmd, capture_output=True, text=True).stdout
    cuerpo_txt, _, codigo = salida.rpartition("\n")
    return int(codigo), (json.loads(cuerpo_txt) if cuerpo_txt.strip() else None)


def ficha(asset):
    """El cuerpo del PUT a partir de lo que devuelve el GET, como hace el formulario."""
    return {k: asset[k] for k in (
        "name", "categoryId", "brand", "model", "serialNumber", "characteristics", "storage",
        "condition", "status", "purchaseDate", "purchaseCost", "currency", "supplierName",
        "invoiceNumber", "warrantyUntil", "locationId", "notes", "macAddress", "imeiOrPhoneNumber")}


def main() -> int:
    _, login = call("POST", "/auth/login", {"email": USUARIO, "password": CLAVE})
    tok = login["accessToken"]

    _, tipos = call("GET", "/asset-categories", token=tok)
    con_serie = next(c["id"] for c in tipos if c["requiresSerial"])

    sufijo = str(abs(hash(os.urandom(8))))[:5]
    creados: list[str] = []

    try:
        _, r = call("POST", "/assets/bulk", {
            "name": "Laptop de prueba", "categoryId": con_serie, "currency": "USD",
            "units": [{"serialNumber": f"EDIT-{sufijo}-A", "macAddress": "AA:BB:CC:00:11:22"},
                      {"serialNumber": f"EDIT-{sufijo}-B"}],
        }, tok)
        creados = [a["id"] for a in r["assets"]]
        uno, otro = creados

        # La MAC del alta se guarda aunque el formulario de alta no la muestre; la API sí la acepta.
        codigo, a = call("GET", f"/assets/{uno}", token=tok)
        check("la ficha trae MAC e IMEI", "macAddress" in a and "imeiOrPhoneNumber" in a, str(a)[:160])

        # ---------- Editar datos y estado de una vez ----------
        cuerpo = {**ficha(a), "name": "Laptop editada", "brand": "Dell", "macAddress": "AA:BB:CC:00:11:22",
                  "status": "InRepair", "condition": "Damaged", "statusReason": "Pantalla rota"}
        codigo, r = call("PUT", f"/assets/{uno}", cuerpo, tok)
        check("la edición con cambio de estado se guarda", codigo == 204, f"{codigo} {r}")

        _, a = call("GET", f"/assets/{uno}", token=tok)
        check("el nombre y la marca cambian", a["name"] == "Laptop editada" and a["brand"] == "Dell")
        check("el estado pasa a En reparación", a["status"] == "InRepair", a["status"])
        check("la condición pasa a Dañado", a["condition"] == "Damaged", a["condition"])
        check("la MAC sigue ahí", a["macAddress"] == "AA:BB:CC:00:11:22", str(a["macAddress"]))

        _, hist = call("GET", f"/assets/{uno}/history", token=tok)
        textos = [h["description"] for h in hist]
        check("la bitácora registra el cambio de estado con su motivo",
              any("Disponible → En reparación" in t and "Pantalla rota" in t for t in textos), str(textos)[:200])

        # ---------- Editar sin tocar el estado no deja evento de estado ----------
        codigo, _ = call("PUT", f"/assets/{uno}", {**ficha(a), "notes": "solo una nota"}, tok)
        _, hist2 = call("GET", f"/assets/{uno}/history", token=tok)
        nuevos = [h["description"] for h in hist2[: len(hist2) - len(hist)]]
        check("editar sin cambiar el estado no anota un cambio de estado",
              codigo == 204 and not any(t.startswith("Estado:") for t in nuevos), str(nuevos))

        # ---------- Lo que la edición no puede hacer ----------
        codigo, r = call("PUT", f"/assets/{uno}", {**ficha(a), "status": "Assigned"}, tok)
        check("no se puede marcar Asignado a mano", codigo == 400, f"{codigo} {r}")

        codigo, r = call("POST", f"/assets/{uno}/status", {"status": "InService"}, tok)
        check("tampoco En servicio por el endpoint de estado", codigo == 400, f"{codigo} {r}")

        codigo, r = call("PUT", f"/assets/{uno}", {**ficha(a), "serialNumber": f"EDIT-{sufijo}-B"}, tok)
        check("no se puede repetir la serie de otro equipo", codigo == 400, f"{codigo} {r}")

        codigo, r = call("PUT", f"/assets/{uno}", {**ficha(a), "serialNumber": None}, tok)
        check("no se puede quitar la serie a un tipo que la exige", codigo == 400, f"{codigo} {r}")

        _, a = call("GET", f"/assets/{uno}", token=tok)
        check("los rechazos no cambiaron nada", a["status"] == "InRepair" and a["serialNumber"] == f"EDIT-{sufijo}-A")

        # ---------- Volver a Disponible ----------
        codigo, _ = call("PUT", f"/assets/{uno}", {**ficha(a), "status": "Available"}, tok)
        _, a = call("GET", f"/assets/{uno}", token=tok)
        check("vuelve a Disponible", codigo == 204 and a["status"] == "Available", a["status"])
    finally:
        limpiar(creados)

    return informar()


def limpiar(creados: list[str]) -> bool:
    if not creados:
        return True

    ids = ", ".join(f"'{i}'" for i in creados)
    sql = f"""
    BEGIN;
    DELETE FROM asset_events WHERE "AssetId" IN ({ids});
    DELETE FROM assets WHERE "Id" IN ({ids});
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
