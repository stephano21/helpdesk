"""
Verifica los tres añadidos de los listados: el resumen que acompaña a cada tabla, la exportación a
Excel y que la paginación no mienta.

Lo que importa aquí no es que los endpoints respondan, sino que **cuadren entre sí**: el resumen,
el total del listado y las filas del Excel tienen que hablar del mismo conjunto de datos cuando se
aplica un filtro. Si se separan, el usuario ve 40 en la franja y recibe 38 en el archivo.
"""
import io
import json
import re
import os
import subprocess
import sys
import zipfile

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


def descargar(ruta, token):
    """Devuelve (bytes, nombre de archivo) de una descarga autenticada."""
    r = subprocess.run(
        ["curl", "-s", "-D", "-", f"{API}{ruta}", "-H", f"Authorization: Bearer {token}"],
        capture_output=True)
    crudo = r.stdout
    corte = crudo.find(b"\r\n\r\n")
    cabeceras = crudo[:corte].decode("latin-1")
    cuerpo = crudo[corte + 4:]
    nombre = ""
    for linea in cabeceras.splitlines():
        if linea.lower().startswith("content-disposition"):
            nombre = linea
    return cuerpo, nombre


def filas_de(xlsx: bytes) -> int:
    """
    Filas escritas en la hoja, sin depender de openpyxl: un xlsx es un zip con XML. El elemento
    llega con prefijo de espacio de nombres (<x:row>), así que la expresión lo contempla.
    """
    with zipfile.ZipFile(io.BytesIO(xlsx)) as z:
        hoja = next(n for n in z.namelist() if n.startswith("xl/worksheets/sheet"))
        xml = z.read(hoja).decode("utf-8", "ignore")
    return len(re.findall(r"<(?:\w+:)?row\b", xml))


# Filas de cabecera que escribe el exportador antes de los datos: título, empresa, la línea de
# filtros cuando la hay, y la cabecera de la tabla. La fila en blanco separadora no se escribe.
def cabecera(con_filtros: bool) -> int:
    return 4 if con_filtros else 3


def main() -> int:
    tok = call("POST", "/auth/login", {"email": USUARIO, "password": CLAVE})["accessToken"]

    # ---------- Equipos: resumen, listado y Excel deben cuadrar ----------
    resumen = call("GET", "/assets/summary", token=tok)
    listado = call("GET", "/assets?pageSize=200", token=tok)
    check("el resumen de equipos responde", resumen is not None and "total" in (resumen or {}), str(resumen)[:120])
    check("el resumen cuadra con el total del listado",
          resumen["total"] == listado["total"], f'resumen={resumen["total"]} listado={listado["total"]}')
    check("el desglose por estado suma a lo sumo el total",
          resumen["available"] + resumen["assigned"] + resumen["inService"]
          + resumen["inRepair"] + resumen["retired"] <= resumen["total"])

    # Con un filtro puesto, los tres tienen que moverse juntos.
    filtrado = call("GET", "/assets/summary?status=Available", token=tok)
    lista_f = call("GET", "/assets?status=Available&pageSize=200", token=tok)
    check("el resumen respeta el filtro de estado",
          filtrado["total"] == lista_f["total"] == resumen["available"],
          f'resumen={filtrado["total"]} listado={lista_f["total"]} desglose={resumen["available"]}')

    xlsx, disposicion = descargar("/assets/export?status=Available", tok)
    check("el Excel de equipos es un xlsx válido", xlsx[:2] == b"PK", str(xlsx[:40]))
    check("el nombre del archivo viene en la cabecera",
          "equipos-" in disposicion and ".xlsx" in disposicion, disposicion[:120])

    esperadas = filtrado["total"] + cabecera(con_filtros=True)
    check("el Excel filtrado trae tantas filas como dice el resumen",
          filas_de(xlsx) == esperadas, f"filas={filas_de(xlsx)} esperadas={esperadas}")

    # El Excel exporta todo lo filtrado, no sólo la página que se está viendo.
    completo, _ = descargar("/assets/export", tok)
    esperadas = resumen["total"] + cabecera(con_filtros=False)
    check("el Excel sin filtros trae el listado completo",
          filas_de(completo) == esperadas, f"filas={filas_de(completo)} esperadas={esperadas}")
    check("exporta más filas que las de una página",
          resumen["total"] <= 2 or filas_de(completo) > 2 + cabecera(False))

    # Los filtros quedan impresos dentro del archivo, para que se sepa de qué era.
    with zipfile.ZipFile(io.BytesIO(xlsx)) as z:
        textos = z.read("xl/sharedStrings.xml").decode("utf-8", "ignore")
    check("el Excel deja constancia del filtro aplicado",
          "Filtros aplicados" in textos and "Disponible" in textos, textos[:200])

    # ---------- Paginación ----------
    p1 = call("GET", "/assets?page=1&pageSize=2", token=tok)
    check("pageSize se respeta", len(p1["items"]) <= 2, str(len(p1["items"])))
    check("totalPages se calcula sobre el total",
          p1["totalPages"] == -(-p1["total"] // 2), f'{p1["totalPages"]} vs {p1["total"]}')
    if p1["total"] > 2:
        p2 = call("GET", "/assets?page=2&pageSize=2", token=tok)
        ids1 = {i["id"] for i in p1["items"]}
        ids2 = {i["id"] for i in p2["items"]}
        check("las páginas no repiten filas", ids1.isdisjoint(ids2))

    # ---------- Personas, actas y tickets ----------
    for nombre, ruta, archivo in [
        ("personas", "/employees", "personas-"),
        ("actas", "/actas", "actas-"),
        ("tickets", "/tickets", "tickets-"),
    ]:
        r = call("GET", f"{ruta}/summary", token=tok)
        check(f"el resumen de {nombre} responde", r is not None and "total" in (r or {}), str(r)[:100])

        x, disp = descargar(f"{ruta}/export", tok)
        check(f"el Excel de {nombre} es válido", x[:2] == b"PK", str(x[:30]))
        check(f"el archivo de {nombre} se llama como toca", archivo in disp, disp[:100])

    # Los tickets filtran por defecto a los abiertos; resumen y listado deben coincidir en eso.
    rt = call("GET", "/tickets/summary?onlyOpen=true", token=tok)
    lt = call("GET", "/tickets?onlyOpen=true&pageSize=200", token=tok)
    check("el resumen de tickets respeta onlyOpen", rt["total"] == lt["total"],
          f'resumen={rt["total"]} listado={lt["total"]}')

    # ---------- Usuarios: el listado pasó a estar paginado ----------
    u = call("GET", "/users?pageSize=1", token=tok)
    check("el listado de usuarios viene paginado",
          isinstance(u, dict) and "items" in u and "total" in u, str(u)[:100])
    check("la búsqueda de usuarios filtra",
          (call("GET", "/users?search=zzzzzznoexiste", token=tok) or {}).get("total") == 0)

    # ---------- El tope de exportación existe y es sano ----------
    check("el resumen de un filtro sin resultados devuelve ceros",
          (call("GET", "/assets/summary?search=zzzzzznoexiste", token=tok) or {}).get("total") == 0)

    return informar()


def informar() -> int:
    print()
    for nombre, ok, detalle in resultados:
        print(("  OK   " if ok else "  FALLA") + f"  {nombre}" + (f"  — {detalle}" if detalle and not ok else ""))
    correctas = sum(1 for _, ok, _ in resultados if ok)
    print(f"\n{correctas}/{len(resultados)} correctas")
    return 0 if correctas == len(resultados) else 1


if __name__ == "__main__":
    sys.exit(main())
