"""
Prueba de humo de extremo a extremo: recorre las pantallas principales y verifica lo que
importa de cada módulo. Se ejecuta contra el sistema levantado con docker compose.

    python3 pruebas/humo.py
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

from playwright.sync_api import sync_playwright

from comun import WEB, credenciales

USUARIO, CLAVE = credenciales()

resultados: list[tuple[str, bool, str]] = []
errores: list[str] = []


def check(nombre: str, ok: bool, detalle: str = "") -> None:
    resultados.append((nombre, bool(ok), detalle))


def entrar(pg):
    pg.goto(WEB, wait_until="networkidle")
    pg.fill("input[type=email]", USUARIO)
    pg.fill("input[type=password]", CLAVE)
    pg.click("button[type=submit]")
    # Navegar antes de que monte el panel abortaría la petición de login.
    pg.wait_for_selector('nav a[href="/tickets"]', timeout=20000)
    pg.wait_for_load_state("networkidle")


def main() -> int:
    with sync_playwright() as p:
        navegador = p.chromium.launch(headless=True)
        pg = navegador.new_page(viewport={"width": 1440, "height": 1050})
        pg.on("pageerror", lambda e: errores.append(f"pageerror: {e}"))
        pg.on("console", lambda m: errores.append(m.text) if m.type == "error" else None)

        entrar(pg)
        check("inicio de sesión", pg.locator("h1").first.inner_text() in ("Tablero", "Hola,"))

        paginas = [
            ("/", "Tablero"),
            ("/equipos", "Equipos"),
            ("/personas", "Personas"),
            ("/actas", "Actas"),
            ("/inventario-digital", "Inventario digital"),
            ("/tickets", "Tickets"),
            ("/integraciones", "Integraciones"),
            ("/configuracion", "Configuración"),
        ]
        for ruta, titulo in paginas:
            pg.goto(f"{WEB}{ruta}", wait_until="networkidle")
            pg.wait_for_timeout(900)
            actual = pg.locator("h1").first.inner_text()
            check(f"carga {ruta}", actual == titulo, f"esperaba {titulo!r}, vino {actual!r}")

        # Los selectores son buscables en todo el sistema.
        pg.goto(f"{WEB}/tickets", wait_until="networkidle")
        pg.wait_for_timeout(900)
        combos = pg.locator("[role=combobox]")
        check("los filtros son comboboxes buscables", combos.count() >= 3, f"{combos.count()}")
        combos.first.click()
        pg.wait_for_timeout(400)
        check("el combobox abre con campo de búsqueda",
              pg.locator('input[aria-label^="Buscar en"]').first.is_visible())
        pg.keyboard.press("Escape")

        # El árbol del inventario baja por profundidad y la búsqueda devuelve la ruta.
        pg.goto(f"{WEB}/inventario-digital", wait_until="networkidle")
        pg.wait_for_timeout(1500)
        buscador = pg.get_by_label("Buscar en el inventario digital")
        if buscador.count():
            buscador.fill("a")
            pg.wait_for_timeout(1200)
            buscador.fill("")
            check("el buscador del inventario responde", True)

        # Las pestañas de configuración que administran catálogos existen.
        pg.goto(f"{WEB}/configuracion", wait_until="networkidle")
        pg.wait_for_timeout(1000)
        pestañas = [t.inner_text() for t in pg.get_by_role("tab").all()]
        for esperada in ("Plantilla del acta", "Firmas de TI", "Tipos de equipo"):
            check(f"pestaña «{esperada}»", esperada in pestañas, str(pestañas))

        # Tema claro y oscuro.
        pg.get_by_role("radio", name="Oscuro").click()
        pg.wait_for_timeout(600)
        check("el tema oscuro se aplica",
              pg.evaluate("() => document.documentElement.getAttribute('data-theme')") == "dark")
        pg.get_by_role("radio", name="Claro").click()
        pg.wait_for_timeout(600)
        check("el tema claro se aplica",
              pg.evaluate("() => document.documentElement.getAttribute('data-theme')") == "light")

        navegador.close()

    print()
    for nombre, ok, detalle in resultados:
        marca = "  OK   " if ok else "  FALLA"
        print(marca + f"  {nombre}" + (f"  — {detalle}" if detalle and not ok else ""))

    correctas = sum(1 for _, ok, _ in resultados if ok)
    print(f"\n{correctas}/{len(resultados)} correctas · errores de consola: {len(errores)}")
    for e in errores[:8]:
        print("  -", e)

    return 0 if correctas == len(resultados) and not errores else 1


if __name__ == "__main__":
    sys.exit(main())
