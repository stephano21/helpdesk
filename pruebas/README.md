# Pruebas

Se ejecutan contra el sistema levantado (`docker compose up -d`).

```bash
python3 -m pip install playwright && python3 -m playwright install chromium   # una sola vez
python3 pruebas/humo.py                  # recorre todas las pantallas
python3 pruebas/inventario_digital.py    # árbol, búsqueda y credenciales
python3 pruebas/firma_por_parte.py       # quitar la firma de una sola parte
python3 pruebas/vinculo_persona_cuenta.py  # ficha y cuenta de la misma persona
python3 pruebas/papelera_inventario.py   # inactivar y restaurar en el inventario digital
python3 pruebas/etiquetas_automaticas.py # etiquetas y códigos que pone el sistema
python3 pruebas/respaldo_base.py         # respaldo, cifrado y restauración real
python3 pruebas/edicion_equipo.py        # editar la ficha y el estado de un equipo
```

Variables opcionales: `WEB_URL`, `ADMIN_EMAIL`, `ADMIN_PASSWORD`.

Las pruebas crean lo que necesitan y lo retiran al terminar, así que se pueden correr varias veces
sin ensuciar los datos. Antes vivían en una carpeta temporal y se perdieron al reiniciar la sesión;
por eso ahora están aquí.

Las credenciales del administrador no están en el código: `comun.py` las toma de `ADMIN_EMAIL` y
`ADMIN_PASSWORD`, del entorno o del `.env` de la raíz (que no va al repositorio).

