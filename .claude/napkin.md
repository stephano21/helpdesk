# Napkin — Custodia (equipos TI + mesa de ayuda)

## Trampas de este repo (leer antes de tocar código)

1. **Filtro multiempresa**: `HelpdeskDbContext.OnModelCreating` arma el filtro global con árboles de
   expresión. Nunca leer `.Value` de un `Guid?` ahí — EF evalúa cada acceso al contexto por separado
   y revienta cuando no hay empresa activa. Comparar nullable contra nullable.
2. **Proyecciones a DTO**: usar `Expression<Func<T, TDto>>`, no un método estático. Un método se
   evalúa en cliente y las navegaciones llegan nulas (`asset.Category.Name` → NullReference).
3. **Postgres y fechas**: `timestamptz` sólo acepta desfase 0. Un `DateTimeOffset` con hora local
   (los SLA) falla al guardar; el `ValueConverter` global del DbContext lo normaliza a UTC.
4. **GroupBy + record**: `GroupBy(...).Select(g => new MiRecord(g.Key, null, g.Count()))` no se
   traduce. Proyectar a tipo anónimo, materializar y mapear en memoria.
5. **Parámetros de consulta en minimal APIs**: un `bool`/`int` no anulable en la firma es
   **obligatorio** y devuelve 400 si falta. Usar `bool?` para los opcionales.
6. **Fechas sin hora en el front**: `new Date("2026-09-07")` es medianoche UTC y en Ecuador se
   muestra un día antes. `formatDate` las arma con componentes locales; no la reemplace por `new Date`.
7. **Componente `Button`**: concatena `className` a sus clases base. Si añade otro componente con
   `{...props}`, ponga el spread **antes** del `className` o lo borrará.
8. **No hay `<select>` nativo**: toda lista desplegable usa `<Combobox>` (buscable, con teclado y
   búsqueda que ignora tildes). El componente `Select` se eliminó a propósito de `components/ui.tsx`;
   reintroducirlo dejaría listas de cientos de filas sin forma de filtrar.
9. **PDF del acta**: cada empresa tiene su plantilla (`ActaHeaderStyle` Band/Plain), su
   `PrimaryColor` (banda y cabecera de tabla) y su `TitleColor` (título), tomados de los PDF
   originales. La página se genera con `Margin(0)` y márgenes propios por sección: es la única
   forma de que la banda llegue al borde. Al tocar el generador, verifique con
   `pdftoppm -png -r 110 acta.pdf out` — `pdftotext` no muestra colores. Para comparar contra el
   original, renderice ambos a `.ppm` y contraste las bandas de color saturado por fila.

10. **Alta de empresa**: `CreateCompanyAsync` debe dar membresía a quien la crea y llamar a
    `ICompanyProvisioningService`. Sin lo primero la empresa queda huérfana (el token sólo lista
    empresas donde el usuario es miembro); sin lo segundo nace sin SLA y los tickets no tienen reloj.
11. **Imágenes protegidas en el front**: una etiqueta `<img>` no manda el token. Las firmas se
    descargan con el cliente autenticado y se muestran desde un blob (`SignatureImage`). Si agrega
    otro recurso privado servido como imagen, siga ese patrón en vez de abrir el endpoint.

12. **Actas históricas**: `LegacyActaInfo` permite número y fecha manuales. Dos reglas que es fácil
    romper: (a) el correlativo sólo se lee del número cuando éste empieza con el prefijo de la
    empresa y trae 6 dígitos — concatenar todos los dígitos de un formato ajeno da valores absurdos
    y dispara el contador; (b) `AssignedAt`/`ReturnedAt` salen de la fecha del acta, no de `UtcNow`,
    o la cadena de custodia queda fechada el día en que se digitó.

13. **Actas y datos congelados**: el acta copia nombre, cargo y datos del equipo al emitirse, a
    propósito. Editar la ficha de la persona NO cambia actas ya emitidas — eso se hace con
    `POST /actas/{id}/sync` (traer datos actuales) o `PUT /actas/{id}` (corregir a mano), y ambas
    descartan las firmas y regeneran el PDF. Con escaneo firmado cargado, el acta se bloquea.

14. **Imágenes en el PDF**: usar siempre `MaxHeight(...).Image(x).FitArea()`, nunca `FitHeight()`.
    FitHeight deja crecer el ancho sin límite y una firma apaisada (7:1 es normal al firmar en
    pantalla) desborda la columna: QuestPDF lanza `DocumentLayoutException` y el endpoint devuelve
    500. Las firmas se recortan al trazo con `ISignatureImageProcessor` antes de guardarse.

15. **Bash y nombres con espacios**: `for x in $(comando)` parte por espacios y rompe nombres como
    "Sebastián Chang". Para recorrer filas use Python o `while IFS= read -r`. Un bucle así llegó a
    escribir datos truncados en la base.

16. **Tema y firmas**: el lienzo de firma dibuja claro en modo oscuro para que se vea el trazo,
    pero `exportTrimmed` reescribe la tinta a #101319 antes de guardar — el acta se imprime en
    papel blanco. Las miniaturas usan la clase `.signature-ink`, que aplica `--signature-filter`
    (invert en oscuro). Si añade otro sitio donde se muestre una rúbrica, use esa clase.

17. **Catálogo de tipos de equipo**: `AssetCategory` NO es `ICompanyScoped` — es compartido por
    todo el grupo, a propósito. `GET /asset-categories` devuelve sólo los activos salvo que se pase
    `includeInactive=true` (lo usa la pantalla de administración). Nunca se borran, se desactivan:
    los equipos existentes y las actas emitidas conservan su tipo.

18. **Respaldos**: `./respaldar.sh` saca base + archivos a `backups/<fecha>/`. Hay que llevarse
    LOS DOS: sólo la base perdería los PDF de actas y las firmas. Las claves quedan fuera del
    respaldo a propósito; sin la `EncryptionKey` original las credenciales de integraciones no se
    descifran al restaurar.

19. **Inventario digital**: `DigitalAsset` es un árbol autoreferenciado con `Path`, `Depth` y
    `SearchText` **derivados** — los mantiene `IDigitalAssetService`, nunca a mano. Tras crear,
    renombrar o mover un nodo hay que llamar a `RefreshBranchAsync`/`MoveAsync`, o la búsqueda y las
    migas de pan quedan desfasadas en toda la rama. `SearchText` va en minúsculas y sin tildes, así
    que la búsqueda normaliza el término con `IDigitalAssetService.Normalize`.
20. **Credenciales del inventario**: el secreto NO sale en ningún listado, sólo por
    `POST /credentials/{id}/reveal`, que además escribe en `audit_logs`. Si agrega otra vía de
    lectura, audítela igual o se pierde el rastro.

21. **IFileStorage es asíncrono a propósito**: contra S3 cada operación es red. No añada métodos
    síncronos ni haga `.Result` — bloquear hilos del servidor degrada toda la app. Para leer use
    `TryOpenReadAsync` (devuelve null si no existe) en vez de `ExistsAsync` + abrir: eso son dos
    viajes a S3 para lo mismo.
22. **El prefijo del bucket NO se guarda en base**: las rutas persistidas son relativas y el
    prefijo se antepone en `S3FileStorage.ToKey`. Gracias a eso se cambia de proveedor o se mueve
    el prefijo sin tocar registros — pero cambiar `STORAGE_PROVIDER` no mueve los archivos, hay que
    sincronizarlos antes (ver README).
23. **El bucket icargy-storage es público** (política `PublicReadGetObject` sobre todo el bucket) y
    lo comparten otras cinco apps. Decisión tomada: se deja así por ahora. Téngalo presente antes
    de guardar ahí algo más sensible.

24. **Firmas por parte**: `DELETE /actas/{id}/sign?isEmitter=` quita una sola. `UpdateAsync` y
    `SyncFromRecordsAsync` descartan AMBAS a propósito (cambió el texto firmado); no las use para
    corregir un lado mal firmado.
25. **Borrar filas por SQL deja archivos huérfanos** en S3 o en el volumen: la base y el almacén
    no están acoplados. Después de una limpieza manual, corra `./limpiar-huerfanos.sh --aplicar`.
26. **Nunca liste S3 con `s3 ls | awk`**: parte los nombres en el primer espacio y hay archivos
    como `MANUAL DE MARCA_ E-FACTURITY-05 (1).png`. Use `s3api list-objects-v2 --output json`.
    Ese error casi borra el logo de EFACTURITY.

27. **Reemitir precarga el MISMO tipo**: la pantalla de reemisión arranca en Entrega si la anulada
    era entrega, y emitirla vuelve a asignar los equipos. Para corregir el tipo hay que cambiar a la
    pestaña Devolución en esa misma pantalla (la API acepta `replacesActaId` en ambos tipos y no
    exige que coincidan). Sin eso, Carolina Peña (EF) quedó con 10 equipos fantasma en nov-2026.

## Comandos frecuentes

```bash
docker compose up -d --build          # levantar todo
docker compose up -d --build api      # sólo la API tras tocar el backend
docker compose down -v                # reiniciar de cero (borra datos y archivos)
docker compose logs api --tail 50
./respaldar.sh                        # respaldo verificado de base + archivos
python3 pruebas/humo.py               # recorrido de todas las pantallas
python3 pruebas/inventario_digital.py # árbol, búsqueda y credenciales
python3 pruebas/firma_por_parte.py    # quitar la firma de una sola parte
./limpiar-huerfanos.sh                # archivos sin dueño en el almacén

cd backend && dotnet build            # compilar backend
cd frontend && npm run build          # compilar y verificar tipos del front

# Migraciones (necesita ConnectionStrings__Default apuntando a la BD real)
export PATH="$PATH:$HOME/.dotnet/tools"
dotnet ef migrations add <Nombre> -p src/Helpdesk.Infrastructure -s src/Helpdesk.Api -o Persistence/Migrations
```

## Al verificar cambios

- Las pruebas viven en `pruebas/`, NO en /tmp: una carpeta temporal se limpia entre sesiones y ya
  se perdió una tanda de scripts así.

- El formato del acta se comprueba contra `docs/actas/*.pdf`: generar una y correr
  `pdftotext -layout acta.pdf -`.
- El aislamiento entre empresas se prueba con `/api/auth/switch-company` y confirmando que los
  listados quedan en 0 y el acceso directo por id devuelve 404.
- El portal del empleado no debe exponer notas internas (`isInternal`) ni el historial (`events`).

## Personas y cuentas

- Una persona es UNA ficha (`employees`). Los equipos y las actas van siempre al `EmployeeId`,
  nunca al `UserId`: la cuenta es sólo la forma de entrar al sistema.
- Si alguien de TI recibe equipos y además usa el sistema, se liga `Employee.UserId` a su cuenta.
  Se hace desde la ficha (`POST /api/employees/{id}/portal-access`) o al crear el usuario en
  Configuración → Usuarios, escogiendo la persona. No se crea una segunda ficha.
- Quitar el acceso (`DELETE .../portal-access`) desactiva la cuenta y cierra sus sesiones, pero
  deja intactos la ficha, sus equipos y sus actas. Devolvérselo reactiva la MISMA cuenta.
- Una cuenta no puede quedar en dos fichas ni una ficha tener dos cuentas: ambas direcciones se
  rechazan con 400 y están cubiertas por `pruebas/vinculo_persona_cuenta.py`.
- `DELETE /api/employees/{id}` da de baja (Status = Inactive), no borra: al limpiar datos de
  prueba hay que quitar la fila por SQL.
- `docker exec` sin `-i` NO recibe stdin: un heredoc a `psql` se pierde en silencio y el script
  parece haber funcionado. Siempre `docker exec -i helpdesk-postgres psql ...`.

## Eliminar nunca borra

- Todo «eliminar» de la aplicación es una inactivación. Las filas se quedan en la base y un filtro
  global de EF (`ISoftDeletable` → `DeletedAt is null`) las oculta de listados y consultas.
- Personas y equipos: `DeletedAt` + estado inactivo, y encima se bloquea con 400 si el equipo está
  asignado; hay que registrar el acta de devolución primero.
- Actas: no se eliminan ni se inactivan. Se ANULAN (`Status = Voided` + motivo) y eso revierte las
  asignaciones asociadas.
- Inventario digital: inactivar un nodo marca la rama completa con UNA misma `DeletedAt`. Esa marca
  compartida es lo que permite restaurar después exactamente lo que se fue junto. Restaurar también
  reactiva a los ancestros de baja —si no, el nodo quedaría inalcanzable— pero sin resucitar a los
  otros hijos de esos ancestros.
- Las credenciales del inventario se inactivan igual, con el secreto cifrado intacto: hace falta
  para poder leer la bitácora de quién la reveló y cuándo.
- La papelera (`GET /api/digital-assets/deleted`) sólo ofrece las raíces de cada rama: los nodos con
  `parentAlsoDeleted` vuelven con su raíz y listarlos sueltos confunde.
- Únicos DELETE físicos que quedan: webhooks, cuentas de correo entrante e integraciones de chat.
  Son configuración de conexión, no historial.
- Al consultar filas inactivadas hay que usar `IgnoreQueryFilters()` Y filtrar la empresa a mano:
  el filtro global se salta entero, también el de multiempresa.

## Códigos y etiquetas: los pone el sistema

- La etiqueta del equipo (IC-LAP-0001) NO viaja en el request: `UpsertAssetRequest` ya no la tiene y
  el servidor la asigna en el alta con `INumberSequenceService.NextAssetTagAsync`. Mandarla a mano
  se ignora en silencio. Al editar tampoco cambia.
- El correlativo es por empresa Y tipo (`asset:LAP`). La primera vez que se usa un prefijo se
  siembra con la etiqueta más alta que ya exista, para no repetir las cargadas antes; y si el
  número cayera sobre una ocupada —hay huecos en las series heredadas— sigue avanzando.
- El código corto del catálogo lo deriva `CatalogCode.From(nombre, usados)`: primero las 3 letras de
  la primera palabra (Laptop→LAP, como el catálogo sembrado), luego variantes con la segunda
  palabra (Impresora térmica→IMT) y por último numeradas. Sirve para tipos de equipo y tipos del
  inventario digital.
- Renombrar un tipo NO recalcula su código: los equipos ya rotulados quedarían con el viejo y la
  etiqueta física dejaría de coincidir.
- El código de la empresa sí se puede dictar al crearla (ICARGY→IC es decisión suya y queda impreso
  en cada acta); si lo dejan vacío se deriva del nombre. Los prefijos ACT-/DEV-/TK- los arma el
  servidor con ese código.
- `Employee.Code` es el código de NÓMINA: viene del sistema de RR.HH., no lo generamos.
- Las pruebas que crean equipos deben devolver `number_sequences` de scope `asset:%` a su valor
  real al limpiar; si no, dejan huecos en la numeración de verdad.

## Respaldos de la base

- Se piden desde Configuración → Respaldos (sólo superadmin: el volcado trae TODAS las empresas,
  los hashes de contraseña y las credenciales del inventario).
- `pg_dump` vive en la imagen de la API y viene del repositorio PGDG, no del de Ubuntu: Ubuntu
  24.04 trae la 16 y pg_dump se niega a volcar una base más nueva que él (la nuestra es 17).
- El servicio es SINGLETON y abre su propio ámbito (`IServiceScopeFactory`): el trabajo sigue
  después de que la petición HTTP termina, así que no puede depender de un DbContext scoped.
- El archivo se sube CIFRADO con `BackupCipher` (AES-GCM por bloques de 1 MiB, marca CSTDBK01).
  Es lo que hace tolerable guardarlo en un bucket con `PublicReadGetObject`: comprobado que la URL
  responde 200 sin credenciales y que lo que entrega no tiene un solo dato legible.
- Restaurar exige `ENCRYPTION_KEY`. Al descargar desde la interfaz sale ya descifrado y listo para
  `pg_restore`; el archivo del almacén por sí solo no sirve sin la clave.
- Sólo un respaldo a la vez: dos volcados simultáneos sólo compiten por la base.
- Eliminar un respaldo SÍ borra el objeto del almacén (es el punto de eliminarlo) pero conserva la
  fila como constancia de que existió y de quién lo quitó.
- `respaldar.sh` sigue siendo el respaldo completo (base + archivos + plantilla del .env); la
  pantalla cubre sólo la base, que es lo que se pide a diario.

