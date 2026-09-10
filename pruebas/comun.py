"""
Datos de acceso para las pruebas. La contraseña del administrador no se escribe aquí: se lee del
archivo .env —que no va al repositorio— o de la variable de entorno, para no dejar una credencial
real dentro del código.
"""
from __future__ import annotations

import os
import sys

RAIZ = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

API = os.environ.get("API_URL", "http://localhost:8080/api")
WEB = os.environ.get("WEB_URL", "http://localhost:3000")


def _del_env(clave: str) -> str | None:
    ruta = os.path.join(RAIZ, ".env")
    if not os.path.exists(ruta):
        return None
    for linea in open(ruta, encoding="utf-8"):
        linea = linea.strip()
        if not linea or linea.startswith("#") or "=" not in linea:
            continue
        nombre, valor = linea.split("=", 1)
        if nombre.strip() == clave:
            return valor.strip().strip('"').strip("'")
    return None


def credenciales() -> tuple[str, str]:
    """Correo y contraseña del administrador con que corren las pruebas."""
    usuario = os.environ.get("ADMIN_EMAIL") or _del_env("ADMIN_EMAIL")
    clave = os.environ.get("ADMIN_PASSWORD") or _del_env("ADMIN_PASSWORD")

    if not usuario or not clave:
        print("Falta ADMIN_EMAIL o ADMIN_PASSWORD: defínalas en .env o en el entorno.",
              file=sys.stderr)
        raise SystemExit(2)

    return usuario, clave
