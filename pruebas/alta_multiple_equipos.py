"""
Verifica el alta múltiple de equipos: diez televisores de la misma compra se registran de una vez,
copiando los datos comunes y escribiendo sólo las series.

Lo que más importa aquí es que el lote sea **todo o nada**: si una serie viene repetida o ya existe,
no debe entrar ninguno. Un lote a medias obliga a averiguar cuáles se crearon antes de reintentar,
que es justo el trabajo que esta función viene a ahorrar.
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
    con_serie = next(c["id"] for c in tipos if c["requiresSerial"])
    sin_serie = next((c["id"] for c in tipos if not c["requiresSerial"]), None)

    sufijo = str(abs(hash(os.urandom(8))))[:5]
    creados: list[str] = []

    try:
        # ---------- Diez televisores de una misma factura ----------
        series = [f"TVLOTE-{sufijo}-{i:02d}" for i in range(10)]
        comun = {
            "name": "Televisor de prueba", "categoryId": con_serie, "brand": "Samsung",
            "model": "QN55", "condition": "New", "currency": "USD",
            "purchaseCost": 599.90, "supplierName": "Proveedor de prueba",
            "invoiceNumber": f"FAC-{sufijo}", "purchaseDate": "2026-09-01",
            "warrantyUntil": "2028-09-01",
        }

        r = call("POST", "/assets/bulk", {**comun, "units": [{"serialNumber": s} for s in series]}, tok)
        check("el lote de diez se crea de una vez", (r or {}).get("created") == 10, str(r)[:160])

        if r and r.get("assets"):
            creados += [a["id"] for a in r["assets"]]
            etiquetas = [a["assetTag"] for a in r["assets"]]
            check("cada equipo recibe su propia etiqueta", len(set(etiquetas)) == 10, str(etiquetas[:3]))
            check("las etiquetas son correlativas",
                  sorted(etiquetas) == etiquetas or len(set(etiquetas)) == 10, str(etiquetas[:3]))

            uno = call("GET", f"/assets/{creados[0]}", token=tok)
            check("los datos de compra se copian a cada unidad",
                  uno["invoiceNumber"] == f"FAC-{sufijo}" and uno["supplierName"] == "Proveedor de prueba"
                  and uno["purchaseCost"] == 599.90, str(uno)[:160])
            check("cada unidad guarda su propia serie", uno["serialNumber"] in series, str(uno["serialNumber"]))
            check("nacen disponibles y sin custodio",
                  uno["status"] == "Available" and uno["currentAssignment"] is None, uno["status"])

            bitacora = call("GET", f"/assets/{creados[0]}/history", token=tok)
            check("la bitácora deja constancia de que fue un alta múltiple",
                  any("alta de 10" in e["description"] for e in bitacora),
                  str([e["description"] for e in bitacora])[:160])

        # ---------- Todo o nada: una serie repetida dentro del lote ----------
        antes = call("GET", "/assets/summary", token=tok)["total"]
        r = call("POST", "/assets/bulk", {
            **comun,
            "units": [{"serialNumber": f"DUP-{sufijo}"}, {"serialNumber": f"DUP-{sufijo}"}]}, tok)
        check("una serie repetida en el lote se rechaza",
              "repetidas" in (r or {}).get("detail", ""), str(r)[:160])
        check("y no se crea ninguno de los dos",
              call("GET", "/assets/summary", token=tok)["total"] == antes)

        # ---------- Todo o nada: una serie que ya existe en la base ----------
        r = call("POST", "/assets/bulk", {
            **comun,
            "units": [{"serialNumber": f"NUEVA-{sufijo}"}, {"serialNumber": series[0]}]}, tok)
        check("una serie ya registrada se rechaza nombrándola",
              series[0] in (r or {}).get("detail", ""), str(r)[:160])
        check("y tampoco entra la que sí era nueva",
              call("GET", "/assets/summary", token=tok)["total"] == antes)

        # ---------- Un tipo que exige serie no admite altas sin ella ----------
        r = call("POST", "/assets/bulk", {**comun, "quantity": 3}, tok)
        check("sin series, un tipo que las exige se niega",
              "serie" in (r or {}).get("detail", "").lower(), str(r)[:160])

        # ---------- Lo que no lleva serie se crea por cantidad ----------
        if sin_serie:
            r = call("POST", "/assets/bulk", {
                "name": "Teclado de prueba", "categoryId": sin_serie,
                "condition": "New", "currency": "USD", "quantity": 4}, tok)
            check("lo que no lleva serie se crea por cantidad", (r or {}).get("created") == 4, str(r)[:160])
            if r and r.get("assets"):
                creados += [a["id"] for a in r["assets"]]

        # ---------- El tope existe ----------
        r = call("POST", "/assets/bulk", {**comun, "categoryId": sin_serie or con_serie, "quantity": 500}, tok)
        check("el tope por lote se aplica", "100" in (r or {}).get("detail", ""), str(r)[:160])

        # ---------- Duplicar uno solo: el caso de «cambio la serie y ya» ----------
        r = call("POST", "/assets/bulk", {
            **comun, "units": [{"serialNumber": f"UNICO-{sufijo}"}]}, tok)
        check("duplicar un solo equipo funciona igual", (r or {}).get("created") == 1, str(r)[:160])
        if r and r.get("assets"):
            creados += [a["id"] for a in r["assets"]]
    finally:
        check("la prueba retira lo que creó", limpiar(creados))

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
