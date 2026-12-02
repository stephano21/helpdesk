"""
Verifica la custodia de área: un televisor de sala no lo recibe nadie a título personal, queda
en servicio en una ubicación y responde por él el responsable del área.

Cubre las dos vías —sin acta, que es lo normal para un equipo atornillado a la pared, y con acta
firmada por el responsable— y la regla que las separa: una ubicación sin responsable no puede
tener acta, porque no hay quién la firme.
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
        # --- Montaje: un jefe de área, una sala sin responsable y otra con él, dos equipos. ---
        jefe = call("POST", "/employees", {
            "fullName": f"Jefe de area {sufijo}", "position": "Jefe Administrativo",
            "status": "Active"}, tok)["id"]
        creados["jefe"] = jefe

        sala = call("POST", "/locations", {
            "name": f"Sala de reuniones {sufijo}", "kind": "MeetingRoom",
            "responsibleEmployeeId": jefe, "isActive": True}, tok)["id"]
        creados["sala"] = sala

        recepcion = call("POST", "/locations", {
            "name": f"Recepcion {sufijo}", "kind": "Reception", "isActive": True}, tok)["id"]
        creados["recepcion"] = recepcion

        tv = call("POST", "/assets", {
            "name": "Televisor de prueba", "categoryId": categoria,
            "serialNumber": f"TVPRUEBA-{sufijo}", "condition": "Good", "status": "Available",
            "currency": "USD"}, tok)["id"]
        creados["tv"] = tv

        tv2 = call("POST", "/assets", {
            "name": "Televisor de prueba 2", "categoryId": categoria,
            "serialNumber": f"TVPRUEBA2-{sufijo}", "condition": "Good", "status": "Available",
            "currency": "USD"}, tok)["id"]
        creados["tv2"] = tv2

        # --- Vía sin acta: es la que basta para un equipo que nadie se lleva. ---
        call("POST", f"/locations/{recepcion}/place-in-service",
             {"assetIds": [tv2], "issueActa": False, "notes": "Montado en la pared"}, tok)

        ficha = call("GET", f"/assets/{tv2}", token=tok)
        check("sin acta el equipo queda En servicio", ficha["status"] == "InService", ficha["status"])
        check("la custodia es de la ubicación, no de una persona",
              ficha["currentAssignment"]["kind"] == "Location"
              and ficha["currentAssignment"]["employeeId"] is None,
              str(ficha["currentAssignment"])[:120])
        check("la ficha queda apuntando al sitio", ficha["locationId"] == recepcion)
        check("no se emitió acta", ficha["currentAssignment"]["deliveryActaId"] is None)

        bitacora = call("GET", f"/assets/{tv2}/history", token=tok)
        check("el movimiento consta en la bitácora",
              any(e["type"] == "PlacedInService" for e in bitacora),
              str([e["type"] for e in bitacora]))

        # --- Una ubicación sin responsable no puede tener acta: no hay quién firme. ---
        r = call("POST", f"/locations/{recepcion}/place-in-service",
                 {"assetIds": [tv], "issueActa": True}, tok)
        check("sin responsable el acta se rechaza con motivo",
              "responsable" in (r or {}).get("detail", ""), str(r)[:140])

        ficha = call("GET", f"/assets/{tv}", token=tok)
        check("el equipo rechazado sigue disponible", ficha["status"] == "Available", ficha["status"])

        # --- Vía con acta: la firma el responsable del área. ---
        r = call("POST", f"/locations/{sala}/place-in-service",
                 {"assetIds": [tv], "issueActa": True}, tok)
        acta_id = (r or {}).get("actaId")
        creados["acta_entrega"] = acta_id or ""
        check("con responsable se emite el acta", bool(acta_id), str(r)[:140])

        if acta_id:
            acta = call("GET", f"/actas/{acta_id}", token=tok)
            check("el acta la firma el responsable", acta["receiverName"].startswith("Jefe de area"),
                  acta["receiverName"])
            check("el acta imprime la ubicación", acta["locationName"] and acta["locationId"] == sala,
                  str(acta["locationName"]))
            check("el acta trae el equipo", len(acta["items"]) == 1)

        ficha = call("GET", f"/assets/{tv}", token=tok)
        check("con acta el equipo también queda En servicio", ficha["status"] == "InService", ficha["status"])

        # --- Qué hay en la sala. ---
        en_sala = call("GET", f"/locations/{sala}/assets", token=tok)
        check("la ubicación lista lo que custodia", len(en_sala) == 1 and en_sala[0]["assetId"] == tv,
              str(len(en_sala)))
        check("la tenencia trae resuelto el nombre del custodio",
              en_sala[0]["custodianName"].startswith("Sala de reuniones"),
              en_sala[0]["custodianName"])

        # --- Una ubicación con equipos dentro no se borra. ---
        r = call("DELETE", f"/locations/{sala}", token=tok)
        check("no se puede eliminar una ubicación con equipos en servicio",
              "en servicio" in (r or {}).get("detail", ""), str(r)[:140])

        # --- Un equipo en servicio no se puede volver a entregar. ---
        r = call("POST", "/actas/delivery", {"employeeId": jefe, "assetIds": [tv]}, tok)
        check("un equipo en servicio no se puede entregar a una persona",
              "custodia" in (r or {}).get("detail", "").lower(), str(r)[:140])

        # --- Retiro de servicio, con acta de devolución. ---
        tenencia = ficha["currentAssignment"]["assignmentId"]
        r = call("POST", f"/locations/{sala}/remove-from-service", {
            "lines": [{"assignmentId": tenencia, "conditionOnReturn": "Fair", "newStatus": "Available"}],
            "issueActa": True}, tok)
        creados["acta_devolucion"] = (r or {}).get("actaId") or ""
        check("el retiro emite acta de devolución", bool(creados["acta_devolucion"]), str(r)[:140])

        ficha = call("GET", f"/assets/{tv}", token=tok)
        check("al retirarlo vuelve a estar disponible", ficha["status"] == "Available", ficha["status"])
        check("y queda sin custodio", ficha["currentAssignment"] is None)
        check("la condición de salida se registró", ficha["condition"] == "Fair", ficha["condition"])

        cadena = call("GET", "/assignments", token=tok)
        cerrada = next((a for a in cadena["items"] if a["id"] == tenencia), None)
        check("la tenencia queda cerrada en el histórico",
              cerrada and cerrada["status"] == "Returned" and cerrada["returnedAt"],
              str(cerrada)[:120] if cerrada else "no encontrada")
    finally:
        check("la prueba retira lo que creó", limpiar(creados))

    return informar()


def limpiar(creados: dict[str, str]) -> bool:
    """Borra el caso de prueba y restituye los correlativos."""
    if not creados:
        return True

    ids = lambda *claves: ", ".join(f"'{creados[c]}'" for c in claves if creados.get(c)) or "NULL"
    equipos = ids("tv", "tv2")
    actas = ids("acta_entrega", "acta_devolucion")
    ubicaciones = ids("sala", "recepcion")

    sql = f"""
    BEGIN;
    DELETE FROM acta_items WHERE "ActaId" IN ({actas});
    UPDATE assets SET "CurrentAssignmentId" = NULL, "LocationId" = NULL WHERE "Id" IN ({equipos});
    DELETE FROM asset_assignments WHERE "AssetId" IN ({equipos});
    DELETE FROM asset_events WHERE "AssetId" IN ({equipos});
    DELETE FROM actas WHERE "Id" IN ({actas});
    DELETE FROM assets WHERE "Id" IN ({equipos});
    DELETE FROM locations WHERE "Id" IN ({ubicaciones});
    DELETE FROM employees WHERE "Id" IN ({ids("jefe")});
    UPDATE number_sequences ns SET "LastValue" = COALESCE(
      (SELECT MAX(a."Sequence") FROM actas a
       WHERE a."CompanyId" = ns."CompanyId" AND a."Type" = 0), 0)
    WHERE ns."Scope" = 'acta:Delivery';
    UPDATE number_sequences ns SET "LastValue" = COALESCE(
      (SELECT MAX(a."Sequence") FROM actas a
       WHERE a."CompanyId" = ns."CompanyId" AND a."Type" = 1), 0)
    WHERE ns."Scope" = 'acta:Return';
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

    # Borrar filas por SQL no toca el almacén; los PDF de las actas quedarían sin dueño.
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
