# Custodia — Gestión de equipos TI y mesa de ayuda

Sistema multiempresa para saber **qué equipo tiene cada persona en cada momento**, respaldar
cada cambio de manos con un **acta numerada y firmada**, y atender las solicitudes de soporte
en una sola cola, vengan por donde vengan.

Nace de las actas que ya se usaban en ICARGY y EFACTURITY (`docs/actas/`): el PDF que genera el
sistema reproduce ese formato, con su numeración `ACT-IC-000-001` / `DEV-IC-000-001`.

---

## Qué resuelve

| Módulo | Qué hace |
|---|---|
| **Inventario** | Ficha de cada equipo con etiqueta interna, serie, características, almacenamiento, costo y garantía. |
| **Personas** | Ficha editable con cédula, cargo, área, contacto, fechas de ingreso y salida, y su acceso al portal. |
| **Catálogos** | Tipos de equipo administrables (código, nombre, si exigen serie, si piden características), compartidos por todo el grupo. |
| **Inventario digital** | Árbol de cuentas, servicios, sitios, apps y credenciales cifradas, con buscador que responde «¿dónde vive esto?». |
| **Custodia** | Cadena completa de tenencias por equipo: quién lo tuvo, desde cuándo, en qué estado lo recibió y lo devolvió. El custodio puede ser una persona o una ubicación de la oficina. |
| **Ubicaciones** | Salas, recepciones y bodegas con su responsable. Ahí quedan *en servicio* los equipos que no recibe nadie a título personal. |
| **Actas** | Emisión de entrega y devolución, correlativo por empresa, PDF con el formato vigente, firma en pantalla y carga del escaneo firmado. |
| **Mesa de ayuda** | Tickets con categoría, prioridad, SLA con horario laboral, responsable, comentarios públicos e internos y adjuntos. |
| **Integraciones** | Correo IMAP → ticket, API pública con clave, webhooks firmados, bots de Telegram y WhatsApp. |
| **Portal** | Los empleados abren solicitudes y siguen su avance sin ver el panel interno. |
| **Listados** | Resumen por filtros sobre cada tabla, paginación con tamaño de página, y exportación a Excel de lo que se está viendo. |

### Duplicar un equipo

Una compra rara vez trae un aparato: trae diez televisores iguales, de la misma factura y con la
misma garantía. Registrarlos uno a uno es teclear trece veces los mismos datos de compra.

En la ficha de cualquier equipo hay un botón **Duplicar**. Copia marca, modelo, características,
almacenamiento, condición, ubicación y —lo que más se teclea— los datos de la compra: proveedor,
factura, costo y garantía. No copia lo que identifica a un aparato concreto: la etiqueta la asigna
el sistema, y la serie, la MAC y el IMEI son de cada unidad. Tampoco copia el estado: un equipo
recién registrado está disponible, por mucho que se haya duplicado de uno que estaba asignado.

Dentro del diálogo se pegan las series, **una por línea**, y se crea un equipo por cada una: pegar
diez crea diez, cada uno con su etiqueta correlativa. Para lo que no lleva serie —un teclado, un
mouse— basta indicar la cantidad. Si sólo se quiere uno, se escribe una serie y ya.

El lote es **todo o nada**. Si una serie viene repetida dentro del propio lote, o ya existe en la
empresa, no se crea ninguno y el mensaje dice cuáles son las que chocan. Un lote a medias obliga a
averiguar cuáles entraron antes de reintentar, que es justo el trabajo que esto viene a ahorrar.
Las series repetidas dentro del formulario se avisan mientras se escriben, sin llegar al servidor.

El tope es de 100 equipos por alta. `POST /api/assets/bulk` hace lo mismo desde la API.

### Tipos de equipo

Se administran en *Configuración → Tipos de equipo*: código, nombre, si el tipo exige número de
serie y si pide características y almacenamiento (los dos campos que el acta imprime para laptops
y celulares, pero no para un mouse). El código forma la etiqueta del equipo: `IC-`**`LAP`**`-0001`.

El catálogo es **común a todo el grupo**: un tipo nuevo queda disponible en todas las empresas, y
así los reportes por tipo cuadran entre ellas. Los tipos no se borran, se desactivan: dejan de
ofrecerse al registrar equipos nuevos, pero los equipos que ya los usan y las actas emitidas quedan
intactos. La pantalla muestra cuántos equipos usa cada tipo antes de que lo desactive.

### Custodia de área

Un televisor de sala de reuniones o una impresora de piso no los recibe nadie en mano. Asignarlos a
una persona diría que se los llevó y obligaría a emitir devolución y nueva entrega cada vez que esa
persona cambia de puesto, por un equipo que nunca se movió de la pared; dejarlos como *Disponible*
diría que están libres para entregar y nadie respondería por ellos.

Para eso existe la **ubicación** como segunda clase de custodio. Se administran en
*Configuración → Ubicaciones*: nombre, tipo de sitio y un **responsable** —jefe de área o encargado
de oficina—. Un equipo puesto ahí queda en estado **En servicio** y su tenencia apunta a la
ubicación, no a una persona.

La tenencia es la misma tabla que abre un acta, así que la cadena de custodia del equipo sigue
siendo una sola: se lee igual tenga eslabones de persona o de sitio.

**El acta es opcional y ésa es la decisión de fondo.** Para un equipo fijo basta la bitácora: el
movimiento queda registrado con fecha, responsable y quién lo hizo. Cuando se quiere la firma
—equipo caro, auditoría, política interna— se marca *Emitir acta* y se genera una entrega normal,
con el correlativo de siempre, que firma el responsable del área; el PDF imprime una línea
**UBICACIÓN** para que quede claro que firma por el sitio y no a título personal.

Una ubicación sin responsable sirve igual para poner equipos en servicio, pero no admite acta: un
acta es alguien firmando, y ahí no hay quién. El sistema lo dice con ese motivo en vez de fallar.

Desde la ficha del equipo: *Poner en servicio* y *Retirar de servicio*. Un equipo en servicio no se
puede entregar a una persona ni eliminar sin retirarlo antes, igual que uno asignado. Una ubicación
con equipos dentro tampoco se borra.

**Gerencia no es un caso aparte.** Un gerente que recibe su laptop es un custodio normal y firma su
acta como cualquiera; lo que cambia con el cargo son los permisos de lectura, no la custodia.

**Ubicación física y custodia son cosas distintas.** Todo equipo puede tener una ubicación en su
ficha —dónde está—, y eso no implica que el área responda por él: una laptop guardada en la bodega
de TI está ahí, sin que la bodega la custodie. Poner un equipo en servicio sí fija ambas.

### Listados, resumen y Excel

Las cuatro pantallas de trabajo —equipos, personas, actas y tickets— comparten la misma mecánica.

**El resumen.** Sobre la tabla hay una franja de cifras que se recalcula con los filtros: en equipos
son el total, los asignados, los que están en servicio, los disponibles, los que están en
reparación y el valor de compra. Responde «de lo que estoy viendo, ¿cuánto hay de cada cosa?» sin
obligar a recorrer las páginas. Viaja en su propia consulta (`GET /api/assets/summary` y sus
equivalentes) y su caché no incluye la página, así que pasar de página no vuelve a calcularla.

**La paginación.** El pie dice siempre cuántas filas hay, cuáles se están viendo y en qué página va,
aunque quepa todo en una sola —antes el conteo se ocultaba cuando había una única página, que es
justo cuando uno acaba de filtrar y quiere saber cuántos quedaron—. El tamaño de página se elige
entre 25, 50, 100 y 200. Los catálogos (tipos de equipo, ubicaciones) llegan enteros de la API y se
paginan en el navegador; los listados grandes y los usuarios paginan en el servidor.

**El Excel.** El botón *Exportar* baja **lo que se está viendo, con los filtros aplicados y sin el
límite de página**: si el listado filtrado tiene 340 filas, el archivo trae las 340, no las 25 de la
pantalla. Cada archivo lleva en su cabecera el título, la empresa, la fecha de generación y los
filtros que se usaron, para que no haya que adivinar de qué era tres meses después. Las fechas y los
importes van con formato de celda, no como texto, de modo que Excel los ordena y filtra bien.

El tope es de 20 000 filas por archivo: al alcanzarlo el Excel sale igual, recortado, y lo avisa
dentro del propio archivo en vez de entregar un listado incompleto en silencio.

| Listado | Resumen | Excel |
|---|---|---|
| Equipos | `GET /api/assets/summary` | `GET /api/assets/export` |
| Personas | `GET /api/employees/summary` | `GET /api/employees/export` |
| Actas | `GET /api/actas/summary` | `GET /api/actas/export` |
| Tickets | `GET /api/tickets/summary` | `GET /api/tickets/export` |

Los tres —listado, resumen y exportación— comparten la construcción de la consulta en el backend.
No es un detalle de estilo: si se separan, la franja dice 40, el Excel trae 38 y nadie sabe cuál
miente. En tickets eso incluye la restricción del portal —un empleado sólo ve lo suyo—, que de
quedarse fuera de la exportación sería una fuga de datos.

### La misma persona en varias empresas

Entre empresas hermanas una persona puede trabajar para dos, o irse de una a la otra. Lo que **no**
hace es mudarse de empresa dentro del sistema: `Employee` está filtrado por empresa, así que
cambiarle el `CompanyId` dejaría sin nombre la cadena de custodia de los equipos que tuvo en la
primera y las actas perderían el enlace a su ficha. Los PDF sobrevivirían —el acta congela el
nombre al emitirse— pero el sistema alrededor quedaría cojo.

Y tampoco es lo que pasa en la realidad: cada empresa lleva su propia relación laboral, sus propias
actas y su propio inventario.

Por eso el botón **Llevar a otra empresa**, en la ficha de la persona, es un artificio: crea una
ficha nueva en la empresa destino copiando cédula, nombre, cargo, área y contacto, y según el caso:

- **Se va a la otra empresa** — la ficha de aquí queda inactiva con fecha de salida. Se exige que
  haya devuelto sus equipos primero; irse con ellos en la mano dejaría al inventario sin custodio.
- **Trabaja para las dos** — las dos fichas quedan activas y puede recibir equipos de cada empresa.

Las fichas quedan enlazadas por `GroupPersonId`, y el panel **En el grupo** muestra en qué otras
empresas está, con su cargo y cuántos equipos tiene a cargo en cada una. No se puede llevar dos
veces a la misma empresa: si ya hay una ficha con ese vínculo o con esa cédula, se avisa.

El acceso al portal **no se copia**: cada empresa decide a quién deja entrar, y el alta de acceso ya
sabe enlazar una cuenta existente por su correo.

### Multiempresa

Una sola base de datos con `CompanyId` en cada tabla y un **filtro global de EF Core** que se
aplica automáticamente a toda consulta. La empresa activa se toma del token, no de una cabecera
ni de un parámetro: un usuario no puede consultar datos de una empresa para la que no tenga token.
Cambiar de empresa (`POST /api/auth/switch-company`) emite un token nuevo.

---

## Puesta en marcha

Requisitos: Docker y Docker Compose.

```bash
cp .env.example .env

# Genere los dos secretos
echo "JWT_KEY=$(openssl rand -base64 32)" >> .env
echo "ENCRYPTION_KEY=$(openssl rand -base64 32)" >> .env
# Edite .env y defina ADMIN_PASSWORD y POSTGRES_PASSWORD

docker compose up -d --build
```

| Servicio | URL |
|---|---|
| Panel web | http://localhost:3000 |
| API | http://localhost:8080 |
| Swagger | http://localhost:8080/swagger |

Al primer arranque la API aplica las migraciones y siembra: el catálogo de tipos de equipo,
las empresas **ICARGY** y **EFACTURITY** con el texto de sus actas, las categorías de soporte,
cuatro políticas de SLA y el usuario administrador de `ADMIN_EMAIL` / `ADMIN_PASSWORD`.
El sistema pide cambiar esa contraseña en el primer ingreso.

### Desarrollo local

```bash
# Base de datos
docker compose up -d postgres

# API  (http://localhost:8080)
cd backend && dotnet run --project src/Helpdesk.Api

# Front (http://localhost:5173, con proxy hacia la API)
cd frontend && npm install && npm run dev
```

`backend/src/Helpdesk.Api/appsettings.Development.json` ya trae claves de desarrollo. **No las use en producción.**

---

## Estructura

```
backend/
  src/Helpdesk.Domain/          entidades, enums y contratos de dominio
  src/Helpdesk.Infrastructure/  EF Core, PDF (QuestPDF), IMAP/SMTP, webhooks, workers
  src/Helpdesk.Api/             endpoints mínimos, autenticación y autorización
frontend/                       React 19 + Vite + Tailwind 4 + TanStack Query
docs/actas/                     los PDF originales que sirvieron de referencia
```

Tres procesos de fondo corren dentro de la API:

- `EmailIngestionWorker` — revisa los buzones IMAP configurados y convierte cada correo en ticket.
- `WebhookDeliveryWorker` — entrega los eventos salientes con reintentos de espera creciente.
- `SlaMonitorWorker` — marca incumplimientos de SLA y emite el evento correspondiente.

---

## Actas

Cada acta congela los datos del equipo en el momento de emitirse, así el PDF sigue siendo fiel
aunque después cambie el inventario.

**Numeración.** `{prefijo}-{correlativo de 6 dígitos partido}`: la entrega n.º 1 de ICARGY es
`ACT-IC-000-001`; la devolución, `DEV-IC-000-001`. El correlativo se incrementa con un `UPSERT`
atómico en Postgres, de modo que dos emisiones simultáneas no pueden repetir número.

**Firma.** Cuatro caminos, y se pueden combinar:

1. **Firma guardada de TI.** Quien entrega los equipos firma todas las actas, así que su rúbrica se
   registra una vez en *Configuración → Firmas de TI* y después se elige de una lista. La firma
   marcada como predeterminada viene preseleccionada al emitir un acta, de modo que sale ya firmada
   por el departamento y sólo queda pendiente la firma de la otra parte.
2. Firma en pantalla (dedo, lápiz digital o mouse), que es lo habitual para quien recibe.
3. Impresión, firma a mano y carga del escaneo (PDF o foto), que queda como evidencia definitiva.
4. Descarga del PDF sin firmar para archivarlo aparte.

Dar de baja una firma guardada no altera las actas ya emitidas: cada acta conserva su propia copia
de la rúbrica del momento en que se firmó.

**Quitar una firma.** Si alguien firmó en el lado equivocado, en el detalle del acta hay un
«Quitar firma» junto a cada parte que ya firmó. Retira sólo esa —la otra se conserva—, devuelve el
acta a *Emitida* y regenera el PDF. Queda registrado en la bitácora.

**Corregir un acta.** El acta guarda los datos tal como estaban al emitirse: si alguien cambia de
cargo en 2027, el acta de 2025 sigue diciendo lo que decía cuando se firmó. Para arreglar un error
—un cargo mal escrito, una serie que faltaba— hay dos acciones en el detalle del acta:

- **Traer datos actuales** vuelve a copiar el nombre y el cargo de la persona y los datos de los
  equipos tal como están hoy en sus fichas.
- **Corregir datos del acta** permite editar a mano lo que se imprime: partes, cargos, ciudad,
  fecha y observaciones.

Ambas regeneran el PDF y **descartan las firmas ya registradas**, porque nadie debe quedar firmando
un texto distinto del que vio; hay que volver a firmar. Un acta con el escaneo del papel firmado ya
no se toca: para cambiarla hay que anularla y emitir una nueva.

**Anulación.** Anular revierte el efecto sobre el inventario: una entrega libera los equipos,
una devolución vuelve a asignarlos —a la persona o a la ubicación que los tenía—. Sólo lo puede
hacer un administrador y exige un motivo.

**Corregir los equipos de un acta: anular y reemitir.** A un acta emitida no se le agregan ni se le
quitan equipos. Es un documento numerado, no un registro: si se le cambia el contenido conservando
el número, el PDF que alguien ya descargó deja de coincidir con el sistema y se pierde justamente lo
que las actas existen para dar. La corrección se hace anulando y emitiendo otra, y la serie queda
contando sola lo que pasó:

```
ACT-IC-000-047   Anulada   «se coló un equipo que no era»
                           → Reemplazada por ACT-IC-000-048
ACT-IC-000-048   Firmada   ← Reemplaza a ACT-IC-000-047
```

Para que eso no signifique rehacer el acta a mano, el detalle tiene **Anular y reemitir**: pide el
motivo, anula, y abre la nueva **precargada** con la misma persona o ubicación, los mismos equipos y
las mismas observaciones. Se corrige lo que estaba mal y se emite. Las dos quedan enlazadas en ambos
sentidos, y el vínculo se navega desde cualquiera de las dos.

Sólo se reemplaza un acta **anulada** —si la anterior sigue vigente habría dos documentos vivos
diciendo lo mismo— y sólo **una vez**: un segundo intento sobre la misma acta se rechaza diciendo
cuál la reemplazó ya.

### Cargar el histórico en papel

Las actas anteriores al sistema se registran con su número y su fecha originales. Al crear un acta,
marque **Acta histórica** e indique el correlativo impreso; si el papel usa otro formato, escriba el
número completo. Tres cosas ocurren entonces:

- La fecha del acta pasa a ser la del papel, así que la tenencia del equipo queda registrada desde
  ese día y la cadena de custodia refleja la historia real, no el día en que se digitó.
- El correlativo automático sube hasta ese número, de modo que las actas nuevas continúan después
  del histórico en vez de chocar con él. Un número con formato propio se respeta tal cual, pero
  queda fuera de la serie automática y no mueve el contador.
- El acta se marca como **Histórica** en la lista y en su detalle, con un aviso mientras no se
  suba el escaneo del original firmado — que es el documento que da fe; el PDF generado es una
  reconstrucción.

Cárguelas en orden cronológico (entrega y después su devolución) y el inventario terminará en el
estado correcto. La lista de actas tiene un filtro para separar el histórico de lo emitido aquí.

**Continuar la numeración.** Si ya venían numerando en papel y sólo quieren que el sistema siga
desde ahí, no hace falta cargar el histórico completo: en *Configuración → Plantilla del acta →
Numeración* se fija el último número usado de cada documento (entregas, devoluciones y tickets) y
el siguiente saldrá a continuación. No se puede bajar por debajo de un número ya emitido.

**Plantilla.** Cada empresa imprime su acta con su propia identidad, tomada de los originales en
`docs/actas/`:

| | ICARGY | EFACTURITY |
|---|---|---|
| Encabezado | Banda de color a todo lo ancho, logo en blanco encima | Sin banda, logo arriba a la izquierda |
| Color de marca | `#1F497D` azul marino | `#502078` morado |
| Color del título | `#0090E8` celeste | `#502078` morado |

Todo eso —el estilo de encabezado, los dos colores, el logo, el título, la declaración, los
prefijos y la ciudad— se edita en *Configuración → Plantilla del acta*, con una vista previa que
muestra cómo quedará impreso antes de guardar. El texto sobre la banda se pone blanco o negro
automáticamente según el color elegido, para que siga siendo legible al imprimir.

Los logos de `docs/logos/` se extrajeron de los PDF originales (son dibujos vectoriales, no
imágenes incrustadas, así que se recortaron de un render a 300 ppp). Si tiene los archivos
originales en PNG o SVG, súbalos en *Configuración → Empresa* y saldrán más nítidos.

> Nota sobre los originales: los PDF de entrega dicen «ACTA DE ENTREGA Y RECEPCIÓN DE **INFORMACIÓN**»
> aunque el cuerpo hable de equipos informáticos. El sistema se sembró con
> «…DE EQUIPOS INFORMÁTICOS»; si prefiere el texto literal anterior, cámbielo en esa pantalla.

---

## Inventario digital

Un árbol de profundidad libre para las plataformas y cuentas: dónde está alojado cada sitio, en qué
cuenta vive cada app, qué se paga y cuándo renueva. Reemplaza la hoja de cálculo plana.

```
AWS · Producción                        (cuenta de proveedor · 418293746501)
├── us-east-1 (Virginia)                (región)
│   ├── i-0ab12cd34ef56789a             (instancia · t3.medium)
│   │   └── tienda.icargy.com           (sitio web · producción)
│   └── icargy-db-prod                  (base de datos · PostgreSQL 16)
└── sa-east-1 (São Paulo)               (región)
Google · Play Console                   (cuenta de proveedor)
└── ICARGY Rastreo                      (app Android · com.icargy.rastreo)
```

Esa estructura es una sugerencia, no una obligación: la jerarquía es libre hasta doce niveles y los
veinte tipos de nodo se administran como cualquier catálogo.

**El buscador responde la pregunta al revés.** Busca en el nombre, el identificador del proveedor,
la URL, la región, las notas y **la ruta completa**, sin distinguir mayúsculas ni tildes. Buscar
`tienda` devuelve `AWS · Producción / us-east-1 (Virginia) / i-0ab12cd34ef56789a / tienda.icargy.com`,
que es exactamente «en qué cuenta y región está». Buscar `us-east-1` lista todo lo que vive ahí, y
`sao paulo` encuentra *São Paulo*.

**Costos y renovaciones.** Un nodo marcado como servicio de pago registra su costo, periodicidad,
forma de pago y próxima renovación, y aparece en el panel «Vence pronto» junto a las credenciales
por caducar.

### Credenciales

Se guardan en el nodo al que pertenecen, cifradas con AES-GCM usando `App:EncryptionKey` —la misma
protección que las credenciales de IMAP y los bots—. Nunca salen en los listados: hay que pedirlas
expresamente, y **cada vez que alguien lo hace queda registrado** con usuario, fecha e IP. En
pantalla el secreto se oculta solo al minuto y hay un botón para copiarlo sin leerlo en voz alta.

Técnicos y administradores pueden revelar credenciales, porque quien opera necesita entrar a las
consolas. Sólo el administrador ve el historial completo de consultas
(`GET /api/digital-assets/credentials/reveals`).

El campo de segundo factor es para anotar **dónde** está (quién tiene la llave física, en qué
teléfono), no los códigos: guardar el segundo factor junto a la contraseña anula su propósito.

> Mover un nodo recalcula la ruta de toda su rama, y el sistema impide mover un nodo dentro de sí
> mismo o de su propia descendencia. Borrar arrastra la rama completa, así que pide confirmación
> indicando cuántos nodos y credenciales se van a perder.

---

## Notas de la interfaz

**Tema claro y oscuro.** El selector está abajo en la barra lateral y también en la pantalla de
ingreso: *Claro*, *Oscuro* o *Automático* (sigue al sistema). La elección se recuerda en ese
navegador y se aplica antes de pintar la página, así que no hay parpadeo al recargar.

Las rúbricas se guardan siempre con tinta oscura, porque el acta se imprime sobre papel blanco.
En pantalla, sobre una superficie oscura se invierten para que sigan siendo legibles, y el lienzo
de firma dibuja con un color que contrasta con el tema activo — al exportar, ese trazo se normaliza
a tinta oscura. Firmar en modo oscuro y en modo claro produce exactamente el mismo PDF.

Todas las listas desplegables son **buscables**: se abren con clic o con `Enter`/`↓`, filtran al
escribir, se recorren con las flechas y se eligen con `Enter`. La búsqueda ignora mayúsculas y
tildes, de modo que escribir `penafiel` encuentra *Peñafiel* y `nomina` encuentra *Analista de
Nómina*; en las listas de personas y equipos también busca por cargo, área, categoría y número de
serie, no sólo por el nombre visible.

---

## Integraciones de soporte

### Correo → ticket

*Integraciones → Correo*: servidor IMAP, usuario y contraseña (con Gmail o Microsoft 365, una
contraseña de aplicación). Las credenciales se guardan cifradas con AES-GCM.

Un correo nuevo abre un ticket. Si el asunto trae el número de un ticket abierto, o el mensaje
responde a un hilo ya conocido, se agrega como comentario en vez de duplicar. Los adjuntos se
guardan junto al ticket.

### API pública

Cabecera `X-Api-Key`; la empresa se deduce de la clave. En base sólo se guarda su hash.

```bash
curl -X POST http://localhost:8080/api/public/v1/tickets \
  -H "X-Api-Key: hd_xxxxxxxx" \
  -H "Content-Type: application/json" \
  -d '{
    "subject": "Servidor de facturación sin respuesta",
    "description": "El monitoreo detectó 3 fallos seguidos.",
    "priority": "Critical",
    "category": "Redes y conectividad",
    "requesterEmail": "monitoreo@icargy.com",
    "assetTag": "IC-PC-0003",
    "externalRef": "zabbix-evt-99182"
  }'
```

`externalRef` hace la operación idempotente: si el mismo sistema reintenta, se devuelve el ticket
ya creado en vez de abrir otro.

Disponibles: `POST /tickets`, `GET /tickets`, `GET /tickets/{numero}`,
`POST /tickets/{numero}/comments`, `GET /assets`, `GET /ping`.

### Webhooks

Eventos: `TicketCreated`, `TicketUpdated`, `TicketStatusChanged`, `TicketCommented`,
`TicketResolved`, `TicketClosed`, `TicketSlaBreached`, `AssetAssigned`, `AssetReturned`,
`ActaIssued`, `ActaSigned`.

Cada envío lleva `X-Helpdesk-Signature: sha256=<hmac>` sobre el cuerpo, con el secreto que se
muestra al crear la suscripción. Verifíquelo antes de confiar en el aviso. Si el destino falla,
se reintenta con espera creciente (1, 2, 4, 8… minutos) hasta `maxAttempts`.

### Telegram y WhatsApp

*Integraciones → WhatsApp y Telegram* genera una URL de webhook con un slug secreto y un verify token.

- **Telegram**: cree el bot con @BotFather y registre la URL:
  `https://api.telegram.org/bot<TOKEN>/setWebhook?url=<URL>`
- **WhatsApp**: use la Cloud API de Meta; pegue la URL y el verify token en la configuración de
  webhooks de la app y suscríbase a `messages`.

El primer mensaje de un chat abre el ticket y el sistema responde con su número; los siguientes
mensajes del mismo chat se agregan a ese ticket mientras siga abierto.

---

## Roles

| Rol | Alcance |
|---|---|
| **Empleado** | Portal: crea solicitudes y ve las suyas. No ve notas internas ni el inventario. |
| **Técnico** | Equipos, personas, actas y todos los tickets de su empresa. Puede firmar actas. |
| **Administrador** | Además configura la empresa, la plantilla del acta, las firmas de TI, usuarios, SLA e integraciones. |
| **Superadministrador** | Ve el grupo completo: da de alta empresas y decide a qué empresas entra cada usuario y con qué rol. |

Un usuario puede pertenecer a varias empresas con un rol distinto en cada una. El superadministrador
lo define en *Configuración → Usuarios → Accesos*. Quitarle una empresa cierra sus sesiones abiertas,
para que un token todavía vigente no siga dando acceso a lo que se le acaba de revocar.

### Crear una empresa

*Configuración → Todas las empresas → Nueva empresa* (sólo superadministrador). Basta el código y el
nombre: los prefijos de numeración se derivan del código, y la empresa nace con sus siete categorías
de soporte, sus cuatro políticas de SLA y con quien la creó como administrador. El logo, los colores
y el texto de las actas se ajustan después en *Empresa* y *Plantilla del acta*.

---

## Seguridad

- Contraseñas con BCrypt (factor 12); tokens de refresco guardados como hash y rotados en cada uso.
- Cambiar la contraseña cierra las demás sesiones.
- Credenciales de integraciones cifradas con AES-GCM (`App:EncryptionKey`).
- Filtro global por empresa en el ORM: el aislamiento no depende de que cada consulta lo recuerde.
- Las claves de API se guardan hasheadas y su valor en claro se muestra una sola vez.
- La API arranca sólo si `Jwt:Key` y `App:EncryptionKey` están definidas.
- Subidas restringidas por extensión y tamaño; las rutas de archivo se validan contra la raíz de almacenamiento.

Antes de exponer el sistema a internet: sirva todo por HTTPS, cambie la contraseña del administrador
y de Postgres, y ponga `ENABLE_SWAGGER=false`.

---

## Almacenamiento de archivos

Los PDF de actas, las firmas, los logos y los adjuntos de tickets se guardan en el volumen de
Docker o en un bucket de S3, según `STORAGE_PROVIDER`:

```bash
STORAGE_PROVIDER=S3
S3_BUCKET=icargy-storage
S3_REGION=us-east-2
S3_KEY_PREFIX=Helpdesk
S3_ACCESS_KEY_ID=...
S3_SECRET_ACCESS_KEY=...
```

Las rutas que se guardan en la base son relativas y **no incluyen el prefijo del bucket**, que se
antepone sólo al hablar con AWS. Por eso se puede cambiar de proveedor, o mover el prefijo, sin
tocar un solo registro. Si deja las credenciales vacías se usa la cadena por defecto del SDK (rol
de la instancia, perfil o variables de entorno), que es preferible en producción a una llave fija.

Para comprobar que el almacén responde —credenciales, permisos, red— hay un diagnóstico que
escribe, lee y borra un objeto de prueba:

```
GET /api/companies/current/storage      (administrador)
→ { "proveedor": "S3 s3://icargy-storage/Helpdesk", "escritura": true,
    "lectura": true, "borrado": true, "milisegundos": 1150 }
```

### Migrar entre proveedores

Cambiar `STORAGE_PROVIDER` no mueve los archivos existentes; hay que copiarlos primero, con la API
detenida o en una ventana tranquila:

```bash
# Local → S3
docker run --rm -v helpdesk_storage-data:/data   -e AWS_ACCESS_KEY_ID=... -e AWS_SECRET_ACCESS_KEY=... -e AWS_DEFAULT_REGION=us-east-2   amazon/aws-cli s3 sync /data s3://icargy-storage/Helpdesk/

# S3 → local
docker run --rm -v helpdesk_storage-data:/data   -e AWS_ACCESS_KEY_ID=... -e AWS_SECRET_ACCESS_KEY=... -e AWS_DEFAULT_REGION=us-east-2   amazon/aws-cli s3 sync s3://icargy-storage/Helpdesk/ /data
```

Después, `docker compose up -d --build api` y verifique con el diagnóstico de arriba.

> **Nota sobre el bucket compartido.** `icargy-storage` tiene una política que concede
> `s3:GetObject` a `Principal: "*"` sobre todo el bucket, y la comparten otras cinco aplicaciones
> (`efacturity`, `factuglobal`, `icargy`, `signoric`, `singefacturity`). Mientras esa política siga
> vigente, cualquiera que conozca la URL de un objeto puede descargarlo, incluidas las actas
> firmadas y las rúbricas. Se decidió mantenerlo así por ahora. Para cerrarlo sólo para este
> sistema, sin afectar a las demás apps, basta añadir a la política del bucket un `Deny` explícito
> sobre `arn:aws:s3:::icargy-storage/Helpdesk/*` para principales ajenos a la cuenta 770340152613;
> en S3 un `Deny` explícito prevalece sobre el `Allow`.

## Copias de seguridad

Dos cosas guardan estado: la base de datos y los archivos (PDF de actas, firmas, logos y
adjuntos). Un respaldo sólo de la base perdería los documentos, así que hay que llevarse ambos.

### Desde el sistema

**Configuración → Respaldos** genera un volcado de la base a pedido y lo guarda en el almacén
configurado (el bucket, si está en S3). Sólo lo ve el superadministrador, porque el volcado incluye
a todas las empresas, los hashes de contraseña y las credenciales del inventario digital.

El archivo se sube **cifrado con `App:EncryptionKey`**, lo que importa porque el bucket es de
lectura pública: quien dé con la URL descarga algo ilegible. Al descargarlo desde la pantalla sale
ya descifrado y listo para `pg_restore`; el objeto del almacén, por sí solo, no sirve sin la clave.

```bash
pg_restore -U helpdesk -d helpdesk --clean --if-exists custodia-2026-09-11_0036.dump
```

Esta pantalla cubre la base, que es lo que se pide a diario. Para llevarse **también los archivos**
sigue estando `respaldar.sh`.

`respaldar.sh` copia el **volumen local**. Con `STORAGE_PROVIDER=S3` los archivos viven en el
bucket, así que el respaldo de esa parte es responsabilidad de AWS (active versionado en el bucket)
o de un `aws s3 sync s3://icargy-storage/Helpdesk/ ./respaldo-archivos/` en su rutina.

```bash
./respaldar.sh                 # deja todo en backups/<fecha>/
./respaldar.sh /Volumes/USB    # o en otra ubicación
```

### Archivos huérfanos

Si alguna vez se borran filas por fuera de la aplicación, sus archivos quedan en el almacén sin
dueño. `limpiar-huerfanos.sh` compara lo que referencia la base contra lo que hay guardado:

```bash
./limpiar-huerfanos.sh            # sólo informa
./limpiar-huerfanos.sh --aplicar  # borra los que sobran
```

Si detecta lo contrario —un archivo que la base espera y no está— aborta sin borrar nada y lo
enumera, porque eso es un problema que investigar, no basura que limpiar.

Cada respaldo incluye la base en formato Postgres (`helpdesk.dump`), la misma en SQL legible, los
archivos (`archivos.tar.gz`), una plantilla del `.env` **sin las claves** y un `COMO-RESTAURAR.md`
con los pasos. El script verifica el dump antes de darlo por bueno: un respaldo que no se puede
leer no es un respaldo.

**Guarde las claves aparte.** `App:EncryptionKey` cifra las credenciales de las integraciones
(IMAP, SMTP, bots). Si restaura con otra clave, esas credenciales no se podrán descifrar y habrá
que volver a escribirlas; el resto del sistema funciona igual. Por eso el respaldo no las incluye.

Para automatizarlo, por ejemplo todos los días a las 2 de la mañana:

```bash
crontab -e
0 2 * * * cd /Volumes/VSCHANG/projects/Helpdesk && ./respaldar.sh >> backups/respaldo.log 2>&1
```
