# A Roleplay Reborn: análisis y roadmap

## 1. Resumen ejecutivo

A Roleplay Reborn (ARR) puede llevar a FFXIV un conjunto de herramientas de rol accesible desde una interfaz persistente: fichas, atributos, habilidades, tiradas y presentación contextual a otros participantes. La idea es viable como plugin de Dalamud si se separan con cuidado tres responsabilidades:

1. **Experiencia local**: ventana lateral, navegación, edición de fichas, preferencias y atajos.
2. **Protocolo de rol**: modelo de personaje, reglas de tirada, visibilidad, validación y mensajes.
3. **Distribución y descubrimiento**: cómo dos clientes acuerdan que pertenecen a la misma sesión de rol y cómo intercambian datos.

La tercera parte es el principal riesgo técnico. Lightless y PlayerSync son sistemas orientados a sincronizar apariencia/mods; la documentación pública consultada no demuestra que expongan un canal general de datos de rol. No conviene acoplar la ficha a ellos ni asumir que estar “synceado” significa que ARR puede publicar datos por ese medio. **La investigación posterior de Slappy & Grabby encuentra que el plugin anuncia emparejamiento propio mediante sync codes**, por lo que su sincronización social no prueba que consuma el estado de Lightless/PlayerSync. El diseño debe incluir adaptadores opcionales para IPC documentado y una vía de sesión propia, explícita y consentida, si se decide alojar un backend.

## 2. Alcance y objetivo de producto

### Objetivo

Ofrecer una mesa de herramientas de rol dentro del juego, rápida de abrir y usable durante una escena, con una experiencia inspirada en la amplitud funcional y el acceso inmediato de Roleplay Redux, adaptada a FFXIV y a la realidad de un plugin cliente.

### Usuarios y casos de uso

- **Jugador individual**: crea una o más fichas, define atributos/habilidades, escribe biografía y controla qué campos muestra.
- **Grupo en escena**: comparte una ficha resumida y resultados de tiradas con miembros compatibles, conectados, presentes y dentro del grupo/sesión autorizada.
- **Organizador/moderador**: configura reglas de tirada para una mesa o evento, modera invitaciones y resuelve discrepancias de versión.
- **Comunidad**: intercambia reglas/presets sin que ARR convierta una hoja de personaje en autoridad sobre estadísticas reales del juego.

### Fuera del alcance inicial

- Alterar combate, enviar acciones de juego, automatizar input o sustituir sistemas de FFXIV.
- Resolver PvP o conflictos narrativos como autoridad incuestionable.
- Suponer que los datos de apariencia de otros plugins dan identidad, presencia o consentimiento para compartir fichas.
- Directorio público global de usuarios, telemetry por defecto o recolección de datos de personajes ajenos.

## 3. Qué aprender de Roleplay Redux

No se ha encontrado un repositorio público con el código fuente del mod Legacy Roleplay Redux. Se distribuye como mod de Steam Workshop; por tanto, este análisis no presenta una inspección del código interno. Sí hay una API pública/documentación de integración y una ficha pública de características. Además, Roleplay Enhanced, continuación para Conan Exiles Enhanced, documenta capacidades actuales relacionadas. La documentación no equivale al código fuente y algunas funciones cambian entre ediciones.

### Hallazgo posterior: Slappy & Grabby

Slappy & Grabby sí publica su plugin y en el manifiesto actual describe un emparejamiento de amigos mediante **sync codes**: el plugin comparte entre sus pares los eventos/estados de grab, slap y leash. La descripción también señala que pregunta antes de permitir hand-holding/leash, salvo que el usuario haya habilitado permiso permanente. Esto apunta a un transporte de aplicación propio, con pares explícitos y consentimiento por acción; no a que Lightless/PlayerSync transporten esos eventos.

La versión inicial de `Plugin.cs` documenta que la deformación visual local no se manda a otros clientes. La descripción/manifest más reciente dice que los pares sí ven las acciones sincronizadas. La lectura correcta es: cada cliente recibe el estado de interacción y lo representa localmente sobre los actores visibles; no se replica el cambio de huesos del emisor como dato de juego. Por eso pueden coexistir una red social propia de Slappy y un actor local ya presente/visible gracias al estado del juego o al sync de apariencia.

La evidencia pública que pude consultar confirma sync codes y controles de consentimiento, pero no permite afirmar todavía el algoritmo exacto de resolución entre una identidad del par y un actor visible, ni si condiciona siempre a party/rango/territorio o usa otro criterio. Esa parte requiere lectura completa del código de la rama actual y no debe darse por resuelta solo por el manifiesto.

### Hallazgo posterior: topología de red de Slappy y Lightless

**Slappy & Grabby:** el manifiesto oficial describe el uso de sync codes para emparejar amigos. Su interfaz de desarrollo incluye estado “Connected to sync”, recuento de conexiones y acción para pedir el número actualizado. Junto con la afirmación de que los pares ven las interacciones, esto es evidencia fuerte de un servicio central de sesión/presencia que empareja y retransmite estado. El código de Slappy que pude inspeccionar no expone en los fragmentos públicos indexados la URL, el transporte ni el protocolo del servicio, así que WebSocket/HTTP y detalles de persistencia quedan sin confirmar. No hay evidencia de conexión directa P2P.

**Lightless:** el flujo público exige autenticar/conectar el cliente a un servicio, obtener UID(s), añadir los UID de los amigos y conectarse. El cliente/servidor público y el repositorio de servicio encontrados son evidencia de una arquitectura cliente-servidor para identidad, permisos y distribución de datos. El emparejamiento es bilateral en cuanto a quién añade/autoriza a quién, pero eso no implica transporte P2P: la transferencia se hace mediante la infraestructura del servicio (y en PlayerSync también se documenta CDN para archivos). No se encontró documentación de una ruta directa cliente a cliente.

**Conclusión de arquitectura para ARR:** usar el modelo “códigos/invitaciones de grupo + backend relay” si queremos experiencia parecida a Slappy. La interfaz puede hacer el emparejamiento explícito, mientras un backend enruta eventos solo entre miembros autorizados. No diseñar sobre P2P ni depender de Lightless/PlayerSync como bus de mensajes. Si el usuario quiere que ARR herede automáticamente su conjunto de pares de esos servicios, eso requiere una API/IPC soportada que exponga esos pares; los flujos públicos revisados demuestran las funciones del servicio, pero no demuestran que exista tal IPC para terceros.

La ficha pública de Redux describe acceso mediante atajo configurable (Shift+R por defecto), ficha accesible desde rueda de emotes, atributos/habilidades y tipos de dados configurables, perks/clases, chat RP con radios y formato, emotes, bios/consentimientos y títulos. La API enseña integración entre cliente y servidor, uso de tablas editables para reglas y codex, y advierte que las llamadas que recalculan una ficha no deben repetirse en exceso. La continuación Enhanced amplía el patrón a varias fichas RP, bios/consentimientos/hojas de dados, búsqueda de rol, tablones y puntos de interés.

### Principios transferibles

1. **Entrada inmediata**: un atajo global abre el hub; que el jugador no tenga que buscar comandos en chat.
2. **Una ficha es un contenedor de sistemas**: identidad, texto, consentimiento, atributos, habilidades y reglas deben poder versionarse y mostrarse por partes.
3. **Datos y reglas configurables**: presets de comunidad facilitan distintas mesas; evitar codificar un único sistema de rol.
4. **Contexto social visible**: compartir ficha, tirar y descubrir gente son acciones distintas con controles separados.
5. **Herramientas modulares**: fichas/tiradas son el núcleo; directorio, tablones, emotes o utilidades comunitarias pueden ser extensiones posteriores.
6. **Interfaz de navegación**: sidebar con secciones y un panel de contenido es una buena metáfora; para Dalamud debe adaptarse a ImGui, escalado, configuración de ventanas y cierre nativo.
7. **Reglas explícitas**: cada tirada debe mostrar fórmula, modificadores, resultado y contexto de la regla para que el resultado sea auditable por la mesa.

### Qué no copiar literalmente

Redux corre como mod del juego/servidor de Conan y puede apoyarse en componentes autoritativos del servidor. ARR empieza como plugin cliente de FFXIV: un resultado local no es prueba criptográfica ni una verdad de servidor. En el MVP, la tirada compartida debe entenderse como resultado consensuado/social, con integridad básica y transparencia, no como una mecánica antitrampas.

## 4. Modelo funcional propuesto

### Ficha

Entidades mínimas:

- `CharacterProfile`: id aleatorio, nombre RP, apodo/título, retrato opcional, descripción corta, lore/biografía.
- `AttributeDefinition` y `SkillDefinition`: id estable, nombre, descripción, tipo/escala y restricciones del preset.
- `ProfileValue`: valor por atributo/habilidad, con origen editable o calculado claramente indicado.
- `ConsentSettings`: campos públicos, campos solo para grupo, consentimiento/temas configurables y preferencia de invitaciones.
- `RuleSet`: versión, dados permitidos, fórmula, límites y presets importables/exportables.

El identificador debe ser aleatorio y local al sistema; no derivarlo de Content ID ni del nombre de personaje. No guardar datos personales innecesarios. Separar identidad de FFXIV de identidad de rol: un mapeo visible a otros solo debe existir dentro de una sesión y por consentimiento.

### Tiradas

- Componer una tirada desde una regla del preset: dado(s), habilidad/atributo opcional, modificador y dificultad opcional.
- Mostrar desglose reproducible: `d20 (14) + Atletismo (3) + modificador (1) = 18`.
- Permitir tirada libre, tirada vinculada a habilidad y tirada enfrentada en fases posteriores.
- Añadir semilla/nonce y metadatos de sesión si la tirada se comparte; definir más adelante si se requiere verificabilidad. No prometer imparcialidad fuerte si el cliente elige su propia aleatoriedad.
- Evitar que mensajes RP normales se mezclen con comandos de tirada o datos estructurados de forma ambigua.

### Visibilidad y presencia

Aplicar un predicado común para que una ficha aparezca automáticamente solo si se cumplen todas las condiciones configuradas:

`cliente conectado + relación de sync válida + presencia elegible + consentimiento aplicable`.

ARR tendrá tres vías de relación con controles distintos:

1. **Código de emparejamiento persistente**: los jugadores usan un código de invitación para localizarse; la relación solo nace después del consentimiento definido. El código no autentica la cuenta ni da acceso por sí solo; nunca se registra.
2. **Sync temporal automático por party**: mientras ambos tengan ARR conectado, estén presentes/visibles en el entorno elegible y pertenezcan a la misma party, el servidor crea una relación efímera. Se retira al salir de party, perder presencia, cambiar a entorno no elegible o desconectarse. Esta vía no debe convertirse silenciosamente en una amistad permanente.
3. **Solicitud desde menú contextual**: en el menú contextual de un jugador/nombre se ofrece “Solicitar sincronización”. El destinatario recibe un popup con **Aceptar**, **Rechazar**, **Aceptar durante esta sesión** y **Bloquear futuras solicitudes**. Aceptar crea un vínculo persistente (a confirmar como regla de producto); “durante esta sesión” crea uno efímero; rechazar no crea vínculo; bloquear persiste en la lista de bloqueos.

Separar **descubrir**, **ver ficha**, **recibir tiradas** y **recibir actualizaciones**. La relación de sync habilita la sesión, pero el dueño de la ficha conserva visibilidad por campo y puede revocar. La automatización por party debe mostrar un indicador claro de que el vínculo es temporal. La proximidad se basa solo en actores visibles/datos de cliente disponibles, sin rastreo global.

### Estados y reglas de relación

| Relación | Cómo nace | Duración | Acción de salida |
|---|---|---|---|
| Código | Importar/agregar código e intercambio mutuo | Persistente hasta eliminar/bloquear | Quitar par o bloquear |
| Party automática | Party común + presencia/visibilidad elegible | Solo mientras se mantenga el contexto | Party termina, presencia expira o cliente desconecta |
| Petición aceptada | El destinatario pulsa Aceptar | Persistente, como relación manual | Quitar par o bloquear |
| Aceptar durante sesión | El destinatario pulsa esa opción | Sesión/party actual | Fin de sesión, party o presencia |
| Rechazo | El destinatario pulsa Rechazar | No crea relación; aplicar cooldown de solicitudes | Puede volver a solicitarse tras el cooldown |
| Bloqueo | El destinatario bloquea al remitente | Persistente hasta desbloqueo manual | No enrutar nuevas solicitudes ni datos entre ellos |

Definir “presente” para el vínculo automático como: actor jugador local visible en la lista de objetos/actores, mismo mundo/territorio/instancia cuando esa distinción esté disponible, y party común. El servidor no puede observar por sí solo si un personaje es visible en la pantalla local; cada cliente debe enviar cambios de elegibilidad mínimos y efímeros. Nunca inferir presencia en el mundo a partir de una cuenta conectada al backend.

## 5. Arquitectura recomendada

```text
UI (sidebar, ficha, tiradas, ajustes)
        |
Aplicación (casos de uso, validación, permisos)
        |
Dominio (ficha, reglas, tiradas, eventos)
        |
Puertos de sincronización
  ├─ LocalStore (primero)
  ├─ Dalamud IPC adapters (si un plugin ofrece API pública útil)
  └─ SessionTransport (backend opt-in o proveedor futuro)
```

### Componentes

- **UI**: ventana lateral gestionada con la API de ventanas de Dalamud; configuración de atajo y estado abierto/cerrado. El panel no debe bloquear el juego ni capturar teclas en campos de chat de forma invasiva.
- **Application**: operaciones como crear perfil, publicar resumen, pedir consentimiento, ejecutar tirada y recibir evento. Aquí se valida pertenencia a sesión.
- **Domain**: tipos serializables sin dependencia de Dalamud; versionado de esquema, reglas deterministas y validación de límites.
- **Persistence**: JSON local versionado al principio, migraciones y copias seguras; importar/exportar presets con confirmación y límites de tamaño.
- **Sync**: interfaz `ISessionTransport` y adaptadores separados. No integrar directamente la lógica de negocio con Lightless/PlayerSync.
- **Observabilidad**: logs técnicos sin volcar biografías/tiradas privadas por defecto; errores legibles y diagnóstico voluntario.

### Contrato de sincronización (borrador)

Eventos compactos y versionados: `Hello`, `PairCodeCreate/Import/Remove`, `SyncRequest`, `SyncRequestDecision`, `Block/Unblock`, `PartyPresenceUpdate`, `SessionJoin/Leave`, `ProfileSummary`, `ProfileVisibilityChanged`, `RollSubmitted`, `ConsentChanged`, `Heartbeat`. Cada mensaje incluye `protocolVersion`, `sessionId`, `senderId` efímero, `messageId`, timestamp y payload validado. El servidor valida autenticación, relación, bloqueos y caducidad antes de enrutar payload. Definir límites de tamaño, rate limit, deduplicación, control de versiones y desconexión.

La auto-relación por party requiere prevención de abuso: transiciones con debounce, lease/TTL corto renovado por heartbeat, no enviar payload de ficha hasta que el otro cliente esté autenticado, vinculado por party y no bloqueado. No exponer una lista pública de usuarios ARR ni permitir enumerar quién usa el plugin.

Un adaptador solo se activa si existe una API soportada, documentación verificable, consentimiento del proveedor cuando proceda y un mecanismo de compatibilidad. Si no hay canal interoperable, ARR debe seguir funcionando localmente y ofrecer una sesión propia opt-in, no fingir sincronía con los plugins de apariencia.

## 6. Investigación y decisiones pendientes

Antes de construir el transporte real, confirmar mediante documentación/repositorios oficiales y pruebas controladas:

1. Verificar en una descarga completa de la rama actual de Slappy el endpoint y transporte, formato de códigos, autorización/expiración, modelo de retransmisión, reconexión y selección del actor visible; las señales públicas apuntan a relay central, pero no revelan detalles de protocolo.
2. Confirmar si Lightless/PlayerSync ofrecen IPC de pares consumible por terceros. Si no lo ofrecen, ARR necesitará su propia lista de miembros de sesión y consentimiento, aunque los jugadores también estén emparejados en un sync de apariencia.
3. Qué significa “presente”: estar online, visible en mundo, misma instancia, en party, distancia configurable o combinación.
4. Si la primera versión exige servidor comunitario propio, host de sesión entre clientes o solo intercambio mediante mecanismos ya existentes.
5. Qué nivel de confianza se espera para dados: casual, reproducible o verificable por terceros.
6. Qué datos son públicos, privados y sensibles; política para bloquear/revocar a un jugador.
7. Si una ficha por personaje de FFXIV basta o se necesitan múltiples identidades RP desde el MVP.
8. Sistemas de reglas iniciales: d20, pool de dados, dados personalizados, atributos con valores libres o un preset de referencia.

## 7. Roadmap detallado y estado actualizado

### Estado general (revisión: 2026-12-30)

El cliente ya cubre la mayor parte del prototipo local y de su flujo de uso. La milestone 8 está implementada en el código actual. **No existe todavía un servidor ARR ni un protocolo de producción**: `src/SyncService.cs` es una sala TCP alojada por un cliente para pruebas en local/LAN. No tiene cifrado ni autenticación y no debe usarse con datos reales ni exponerse a Internet. La futura infraestructura sustituirá este transporte por HTTPS y WebSocket con autenticación y relay central.

| Área | Estado | Nota |
|---|---|---|
| Interfaz principal, navegación, apariencia y accesos | Hecho en el prototipo | Incluye hotkey, vista de tiradas y cambios iterativos de UI. |
| Fichas locales, retratos, creación, atributos, habilidades y progresión | Hecho en el prototipo | El modelo de reglas sigue siendo el preset inicial inspirado en D&D 5e, no un motor multijuego. |
| Tiradas, ventaja/desventaja, ajuste extra, dado libre, chat e historial | Hecho en el prototipo | Resultados generados por cliente, sin garantía antifraude. |
| Miniwidget y comandos `/arr` | Hecho en el prototipo | Incluye abrir/cerrar, widget/mini, tiradas y cambio de ficha. No es una API IPC externa. |
| Localización | Hecho en el prototipo | Inglés por defecto y catálogo para inglés, japonés, alemán, francés y español. Requiere revisión humana de traducciones y cobertura futura de textos nuevos. |
| Transporte local entre dos clientes | Prueba de concepto | TCP directo en LAN; debe retirarse o quedar aislado como herramienta de desarrollo. |
| Identidad ARR, API central, perfiles remotos y autoridad del servidor | Pendiente | Es el siguiente bloque de trabajo. |
| Emparejamiento persistente/temporal, solicitudes y relay instantáneo | Pendiente | El cliente aún no implementa estas relaciones de producto. |
| Panel administrativo privado y operación segura | Pendiente | No existe todavía. |
| Envío al repositorio oficial | Pendiente | Requiere evaluación previa con Dalamud, documentación, pruebas y revisión de autoría/uso de IA. |

### Decisiones de arquitectura para el servidor

#### Tecnología

Recomiendo **ASP.NET Core en .NET 10 LTS**, con Minimal APIs para REST, un hub de **ASP.NET Core SignalR** sobre TLS para eventos en tiempo real y PostgreSQL para datos duraderos. El plugin ya está en C#/.NET, y el usuario conoce APIs web: se conservan endpoints HTTP/JSON fáciles de inspeccionar mientras SignalR mantiene comunicación bidireccional sin polling continuo para tiradas, cambios de ficha, peticiones y presencia. SignalR usa WebSocket cuando está disponible y aporta modelo de hub, grupos y reconexión de cliente; así evitamos escribir y mantener a mano framing, heartbeats y reconexión sobre un WebSocket crudo. A esta escala, la diferencia de rendimiento no justifica empezar con protocolo bajo nivel propio. Mantendría el sistema como un único servicio desplegable al comienzo; no hacen falta microservicios ni Redis en el MVP. El panel de administración puede ser una app React/TypeScript servida por el mismo host, o Razor si se prioriza reducir piezas.

REST se usa para registro y renovación de sesión, CRUD de perfiles, códigos y relaciones, preferencias, moderación y estado de cuenta. SignalR mantiene el canal autenticado y bidireccional para eventos autorizados; su payload de aplicación llevará versión, id de evento, secuencia/revisión y tamaño acotado. Todo irá por HTTPS/WSS; el backend nunca hablará con servidores de Square Enix ni enviará datos por el chat de FFXIV.

#### Por qué estas tecnologías y alternativas

La elección no es requisito: es la opción inicial que mejor encaja con este plugin C# y con un backend pequeño. Si el operador ya maneja otra stack mucho mejor, ese criterio puede pesar más que compartir lenguaje.

| Opción | Ventajas aquí | Costes / cuándo elegirla |
|---|---|---|
| ASP.NET Core/.NET 10 | Mismo ecosistema del plugin; tipos y contratos C# reutilizables/generables; buen soporte async para WebSockets; rendimiento alto y despliegue como servicio único. | El panel web necesita su propio frontend o Razor; hay que aprender y operar ASP.NET si el equipo no lo conoce. |
| PHP + Laravel | Excelente para CRUD y paneles administrativos; ecosistema familiar en hosting web; MariaDB/MySQL son fáciles de operar. | El relay WebSocket persistente suele añadir un worker/servicio y más piezas; escogerlo si el usuario ya domina Laravel y despliegue PHP. |
| Python + FastAPI | Muy rápido para prototipar REST y validaciones; WebSocket soportado; legible. | Disciplina de tipos/esquemas y packaging/deploy dependen más de convenciones; buena alternativa si Python es la stack conocida. |
| Java + Spring Boot | Ecosistema maduro, seguridad e infraestructura completas, gran soporte empresarial. | Más configuración y consumo inicial para un servicio ARR pequeño; elegirlo si ya hay experiencia Java/infra. |
| Node.js + TypeScript | Una sola stack para panel y API; buen encaje con WebSocket y contratos TS. | No comparte tipos con el plugin C# y necesita mantener toolchain JS; excelente si se prioriza el frontend y TypeScript es la experiencia principal. |

PostgreSQL frente a MongoDB: cuentas, fichas, pares, peticiones, bloqueos y expiraciones tienen relaciones, restricciones únicas y cambios que deben confirmar juntos; las transacciones, claves foráneas e índices relacionales encajan bien. Las fichas pueden guardar atributos/reglas variables en `jsonb`, mientras cuentas, versiones y relaciones quedan en tablas normalizadas. MongoDB sería atractivo si el perfil fuese casi siempre un documento autocontenido, con pocas relaciones cruzadas; los cambios entre varios documentos y la consulta de emparejamientos requieren más diseño. Mongo soporta transacciones multi-documento, pero su documentación advierte que cuestan más que una escritura a documento único.

MariaDB/MySQL también funcionan y no son una mala elección. Si el usuario domina MySQL/MariaDB y quiere administrar su propia instancia, se puede cambiar sin rediseñar el producto: usar migraciones, evitar características exclusivas de PostgreSQL en el dominio y probar equivalencia de constraints/JSON/locking. Mi preferencia por PostgreSQL es por buen equilibrio entre modelo relacional y campos JSON cambiantes, más que por una ventaja de velocidad para la carga prevista.

#### Hash, cifrado en cliente y la directiva de datos

Un hash sirve para comparar un valor sin recuperarlo, no para sincronizar una ficha legible. Se puede almacenar un HMAC/hash del código de emparejamiento para buscarlo, pero no hashear nombres, descripciones, atributos o edad si otros jugadores deben verlos después.

El cifrado de extremo a extremo con clave que solo conocen los clientes protegería el contenido frente al operador del servidor, pero impide que este lea la ficha, valide sus campos y reglas, la edite en el panel o calcule una tirada autoritativa con esos valores. El servidor podría validar el tamaño/formato exterior, controlar quién posee el blob y retransmitir ciphertext; el cliente tendría que descifrar. Para compartir, los clientes autorizados necesitarían recibir claves/permisos, y la recuperación de cuenta no podría restaurar contenido sin una copia de la clave. Eso no es lo mismo que cifrar discos/backups con una clave del servidor: en ese caso el proceso del backend sí descifra y procesa datos.

Por tanto, la arquitectura tiene dos modos incompatibles que el comité de aprobación debe ayudar a elegir: **(A) backend de confianza** que valida y procesa fichas, con riesgo de que se considere subida de datos personales; **(B) contenido E2EE** con el servidor como directorio mínimo/relay, sin edición admin ni cálculo autoritativo central. Cifrar los datos con una clave disponible al servidor protege discos o copias robadas, pero no convierte automáticamente en “no subida” la información recibida por el backend. No presentar hash/cifrado como un atajo para sortear la política.

#### Identidad y credenciales

- Al primer uso se crea una identidad **ARR** aleatoria, separada del login de FFXIV. No se debe intentar usar el nombre de personaje, Content ID, Account ID ni otro identificador observado en memoria como identidad del backend.
- Las restricciones oficiales de Dalamud dicen que el plugin no puede recopilar Account IDs de personajes ajenos. El anuncio sobre IDs también explica que esos identificadores permiten vincular personajes y son especialmente sensibles. La propuesta debe evitar por completo recogerlos incluso si el cliente pudiera leerlos.
- El backend emite un token de acceso breve y un refresh token opaco revocable. El plugin conserva el refresh token en Windows Credential Manager/DPAPI si la API disponible lo permite; el servidor guarda solo un verificador/hash del refresh token para poder validarlo y revocarlo. Nunca se incluye una clave maestra del servidor dentro del plugin ni se muestra el token en el panel. Si no se puede usar almacenamiento protegido, el token debe ser de alcance mínimo, revocable y explicado al usuario.
- El código público de emparejamiento es solo un localizador/invitación, no una contraseña de cuenta. Debe tener suficiente entropía, rotación y revocación; el servidor guarda un hash/HMAC y limita intentos. Nunca aparece en logs.
- La recuperación de cuenta es una decisión pendiente. No asumir correo electrónico ni recopilarlo por defecto: puede bastar una cuenta anónima ARR con exportación/transferencia de credenciales, o se puede diseñar una recuperación voluntaria aparte.

#### Ficha autoritativa y tiradas

El servidor es la autoridad para las fichas remotas. El plugin manda una operación, el backend valida propietario, versión, tipos, rangos, edad mínima, habilidades y límites de reglas, guarda en transacción y devuelve el documento canónico con una revisión nueva. Usar control optimista de concurrencia (ETag/revision) para no pisar cambios simultáneos. El cliente puede mantener una caché para abrir rápido, pero la marca como obsoleta/pendiente y no afirma que un cambio sea válido hasta recibir confirmación. Offline, el usuario puede consultar la última copia; las ediciones quedan pendientes y se reconcilian o rechazan al reconectar.

Para reducir trampas en tiradas compartidas, el cliente envía la intención (prueba, ventaja/desventaja, extra y motivo), no el resultado final. El servidor obtiene d20 con un generador criptográfico, calcula bonificadores a partir de la ficha vigente y retransmite un evento con fórmula completa. Deben definirse límites del modificador extra y qué ajustes no puede verificar el servidor. Esto mejora la consistencia, pero no convierte las reglas sociales en antitrampas perfectas. Historial de tiradas queda en cliente por defecto; el relay conserva el evento solo en memoria el tiempo necesario para entregarlo.

#### Emparejamiento y presencia

- **Código persistente**: buscar al destinatario por el código, crear petición y requerir aceptación del otro jugador; después crear el vínculo hasta revocación/bloqueo. Un código no debe dar acceso a la ficha por sí solo.
- **Solicitud contextual**: ofrece aceptar, rechazar, aceptar por 24 horas o bloquear futuras solicitudes de esa persona. El estado temporal caduca en servidor. En el cliente, bloquear también debe impedir notificaciones futuras y revocar el flujo.
- **Party automática futura**: opt-in y desactivada por defecto. El servidor no conoce ni verifica la party; el cliente solo puede informar de su contexto. Tratarlo como una señal no confiable, efímera y revocable, con lease/TTL y sin historial de ubicación.
- **Presencia y actor visible**: “online en ARR” no demuestra “visible en esta instancia”. La visibilidad local y la instancia solo las puede observar cada cliente. Transmitir al servidor una afirmación efímera mínima; no persistir zonas, ubicación ni lista de actores.
- **Riesgo clave del menú contextual**: el plugin necesita asociar el objetivo clicado con una sesión ARR real, pero nombre+servidor no identifica inequívocamente una cuenta y puede falsificarse/colisionar. No resolverlo recopilando Content ID ni Account ID. Antes de programarlo hay que validar en Dalamud Discord una forma permitida y confiable, probablemente con un handshake/consentimiento explícito o un código temporal visible. Si no existe, el fallback seguro es pedir código desde ARR en lugar de prometer un click derecho directo.
- No se ha confirmado por la documentación pública que Lightless/PlayerSync den un IPC general para compartir las relaciones. El backend ARR tendrá sus propios pares; no hereda ni inspecciona automáticamente esos syncs.

#### Panel y privacidad operativa

El panel será una **aplicación web accesible desde navegador**, en un hostname administrativo separado del API público, protegida por certificado de cliente TLS (mTLS). El navegador presenta el certificado al conectar; el proxy valida la cadena contra una CA privada controlada por el operador, permite solo ese certificado y deniega el resto antes de servir el panel. El backend administrativo vuelve a exigir autorización; la certificación mTLS es la puerta de entrada, no una ruta oculta ni el certificado TLS normal del sitio. Deben existir expiración, revocación y reemplazo seguros del certificado y su clave privada. Una allowlist IP podría añadirse como segunda capa, pero no es el control principal.

El API del plugin y el panel tendrán hostnames/rutas y políticas separadas. Un certificado administrativo nunca se distribuye con el plugin. DNS puede publicar el hostname del panel, pero sin el certificado no debe revelar la aplicación ni aceptar endpoints administrativos. La base de datos solo escucha en loopback o red privada.

El monitor pedido se implementa como un **buffer de resúmenes en memoria del servidor con TTL de 60 segundos**, que el panel web muestra en vivo (por WebSocket administrativo o lectura periódica). Al expirar cada minuto el servidor borra esos registros. La página puede mostrar los eventos recibidos durante la sesión abierta, pero no los guarda en local storage, cookies ni base de datos; al recargar, solo recibe los últimos 60 segundos disponibles. Mostrar ruta, método, código, latencia, resultado de validación y un id ARR truncado/seudónimo. No escribir payloads, textos de ficha, historial de chat, cookies, headers de Authorization, tokens, códigos, IP o cuerpos de petición en logs de app, proxy, APM ni archivos. También hay que desactivar los logs de request del proxy/proveedor o configurar la mínima retención compatible con la operación.

Las acciones administrativas tampoco dejan un historial de peticiones: la base conserva el estado resultante (por ejemplo, el ban vigente), no el request que lo produjo. Cuenta administrativa separada de las cuentas ARR. Administrar y revocar el certificado sin almacenar eventos de navegación no impide que el proveedor de hosting tenga sus propias métricas de red; revisar sus controles/retención o elegir proveedor según ese límite.

#### Reinicios y ciclo de vida

Al inicio se programará un reinicio diario **del servicio API/relay**, no de la VM completa ni de PostgreSQL, en una hora de baja actividad. El servicio detiene nuevas conexiones, cierra WebSockets con un código de mantenimiento, arranca de nuevo y pasa health checks; el cliente reconecta con backoff. Medir tiempo de arranque, duración del corte y RAM creciente durante una prueba prolongada. Si el arranque es rápido y la política sigue siendo útil, mantenerlo; si produce cortes notorios o no libera memoria relevante, discutir bajar la frecuencia. Reiniciar cada día es una política operativa conservadora, no sustituto de corregir una fuga.
### Flujo de datos acordado

```text
Plugin ARR -- HTTPS/REST --> API ARR -- PostgreSQL (cuentas, fichas, relaciones, bans)
     |                          |
     +------ WSS/SignalR -------+---- relay en memoria --> clientes autorizados

Navegador del operador -- mTLS (certificado cliente) --> panel web privado + API administrativa
```

No P2P, no conexión a servicios de FFXIV, no uso del chat de juego como bus, ni publicación de la URL privada del panel. El feed JSON de repositorio de Dalamud es solo distribución; no es API privada ni almacén de autenticación.

### Coste y carga inicial estimada

No hay un número fiable de usuarios aún, así que dimensionar por un primer objetivo de hasta ~100 conexiones activas simultáneas y medir antes de ampliarlo. Ejemplo conservador: 100 clientes activos, 20 eventos por cliente/hora, cada evento de 1 KB y cinco receptores; eso representa unos 2,000 eventos/h de entrada, unas 10,000 entregas/h, aproximadamente 10 MB/h de payload de salida antes de overhead. A ocho horas diarias serían alrededor de 2.4 GB/mes de salida. Las fichas son mayores pero cambian con mucha menos frecuencia. Esto es una hipótesis de planificación, no una predicción de tráfico real.

Recomendación de arranque: una VM Linux con 2 vCPU y 2–4 GB RAM para API, WS y PostgreSQL pequeño en la misma máquina, snapshots/backups programados y métricas básicas. 1 GB puede quedarse corto ejecutando .NET y PostgreSQL juntos. No poner Redis ni una base administrada de inicio. Presupuesto mensual indicativo, antes de impuestos, dominio y extras:

| Proveedor | Plan publicado de referencia | Precio de lista | Evaluación |
|---|---:|---:|---|
| DigitalOcean | Basic, 2 GiB / 1 vCPU / 50 GiB | USD 12/mes | Fácil de prever; opción razonable para 2 GB. Su tabla también lista 4 GiB / 2 vCPU a USD 24/mes. |
| Amazon Lightsail | Linux con IPv4, 2 GiB / 2 vCPU / 60 GiB | USD 12/mes | Precio y cuota de transferencia incluidos; buena si ya se usa AWS. |
| Vultr | Cloud Compute compartido, 2 GiB / 1 vCPU | USD 10/mes en el tarifario oficial consultado | Alternativa de precio; confirmar región, IPv4 y tarifa vigente en el checkout. |
| Hetzner | CX22, 4 GiB / 2 vCPU / 40 GiB | €3.79/mes (precio publicado en junio de 2024) | Buen candidato por coste en Europa, pero cifra histórica: confirmar precio actual, IPv4, región e impuestos antes de comprar. |

Con VM, dominio y copias, esperaría aproximadamente **USD 10–25/mes** según proveedor, plan, backups e impuestos; el dominio suele cobrarse por año y depende del TLD. DNS gestionado puede empezar en un plan gratuito; pagar DNS no es necesario para la arquitectura básica. No recomiendo comprar nada todavía: primero hacer un spike de protocolo/carga y revisar políticas.

### Proveedores: recomendación

Para empezar miraría **Hetzner** en una región europea si el usuario está en Europa y la tarifa vigente cuadra, o **DigitalOcean/Lightsail** si se prefiere consola sencilla y precio fácil de prever. La localización del VPS, soporte, copias, IPv4 y facilidad de recuperación importan más que diferencias pequeñas de CPU. Mantener el dominio en un registrador y DNS gestionado aparte, con registros públicos solo para `api` y sin registro público para `admin`.

Para el panel mTLS puede usarse Nginx o Caddy delante del servicio: el proxy exige el certificado cliente en el hostname administrativo y enruta el tráfico validado al panel. El hostname público del API no exige ese certificado. Un túnel SSH no es necesario para el flujo normal de administración. Cloudflare Tunnel/Access no es la opción inicial porque añade un tercero en la ruta y sus propios metadatos/logs deben revisarse contra el requisito de retención.

### Revisión necesaria antes de construir funciones de red

La política oficial de Dalamud prohíbe recopilar Account IDs de personajes ajenos y recomienda consultar en su Discord si hay duda. Dalamud permite backends de mantenedores, pero sus criterios técnicos de aprobación también dicen que el plugin no debe subir datos personales; la idoneidad de datos necesarios se estudia caso por caso. La ficha completa que ARR quiere guardar (nombre, edad, género, orientación, biografía, atributos) puede entrar en esa zona de revisión. **No asumir que el repositorio oficial aceptará sincronizar fichas completas**. Llevar al equipo de aprobación una descripción concreta de campos, propósito, consentimiento, retención y modo de borrar antes de construir el API remoto.

El emparejamiento contextual y el reporte de presencia del juego necesitan esa misma conversación previa. La documentación técnica recomienda TLS con hostname DNS, mínimo de datos, fuente del servidor abierta y sencilla de autoalojar, y ofrecer al usuario una URL de backend propia cuando sea viable. Diseñar ARR para configurar el hostname del backend y no conectar a una IP literal. No asumir aprobación automática por ser roleplay.

También hay que revisar D17: plugins nuevos se envían primero al track `testing`, con fuente pública vinculada a un commit exacto y manifest; la política de IA vigente exige revelar el nivel de uso si supera autocomplete y que el autor comprenda, verifique y pruebe lo enviado. ARR se ha desarrollado con asistencia de IA, así que quien prepare el PR debe revisar la categoría y redactar personalmente la declaración requerida.

## 8. Roadmap siguiente: backend central y distribución

Las milestones locales 1–4 y la milestone de usabilidad 8 están completadas como **prototipo cliente**. De las milestones 5–6 hay ficha local, chat e historial, pero siguen pendientes la consulta pública entre jugadores y todos los flujos reales de emparejamiento. A partir de aquí, las fases están ordenadas para evitar diseñar identidad/presencia sobre datos que Dalamud no permita recopilar.

### Milestone 9 — Política, privacidad y protocolo (bloqueante)

- Consultar por escrito con el equipo de aprobación si subir los campos de ficha solicitados es aceptable y qué subconjunto/cambios harían falta para el repositorio oficial. Esta es una decisión de viabilidad del producto, no solo una tarea de hardening.
- Consultar con el equipo de aprobación de Dalamud antes de desarrollar correlación de jugadores, party/visibilidad y menú contextual.
- Cerrar modelo de identidad ARR, recuperación de cuenta, datos mínimos y borrado/retención.
- Definir contratos REST y eventos WebSocket, límites de tamaño, versiones, errores, reconexión y rate limits.
- Definir amenazas: robo de token, enumeración de códigos, perfiles no autorizados, flooding, replay, abuso del panel, ban evasion.
- Documentar qué se guarda en PostgreSQL, qué vive solo en RAM y qué jamás se recopila.
- Diseñar backend abierto, simple de autoalojar, y hostname configurable, salvo que la respuesta del equipo recomiende límites distintos.
- Entregables: ADR, mapa de datos, modelo de amenazas, OpenAPI inicial y máquina de estados de sync.
- Criterio: política revisada; no dependemos de identificadores prohibidos ni de un método de menú contextual no aprobado.

### Milestone 10 — Backend mínimo y operación segura

- Crear servicio ASP.NET Core/.NET 10, Docker/compose para desarrollo, PostgreSQL, migraciones y secretos fuera del repositorio. Repositorio previsto: [Runnestar/A-Roleplay-Reborn-Server](https://github.com/Runnestar/A-Roleplay-Reborn-Server), privado durante desarrollo; preparar distribución de fuente del backend si la publicación oficial exige apertura.
- Añadir `/health`, HTTPS/WSS local de desarrollo, CORS acotado para panel y rate limiting.
- Registro anónimo ARR, tokens de acceso/refresco revocables y versionado del cliente.
- Buffer de observabilidad en RAM con expiración exacta de 60 segundos; asegurar que aplicación, reverse proxy, APM y host no escriban cuerpos o credenciales.
- Pruebas de API, migraciones, validación de input, rate limit y caída/reinicio.
- Salida: servidor desplegable en staging con usuarios ARR vacíos, sin datos de FFXIV.

### Milestone 11 — Perfiles remotos autoritativos

- CRUD de fichas, listados paginados, visibilidad por campo, retrato y política de tamaño/almacenamiento.
- Validación de nombre/edad/rangos, pertenencia, revision/ETag, idempotencia y migraciones.
- Aprobación del servidor antes de confirmar cada cambio; caché local de lectura y cola visual de cambios offline.
- Política explícita de borrado y exportación. Decidir si retratos van en DB u object storage; evitar URL arbitraria.
- Criterio: dos clientes ven el mismo estado canónico y cambios concurrentes no se pierden.

### Milestone 12 — Migrar el cliente a auth y perfil remoto

- Añadir cliente REST tipado, gestión del ciclo de sesión, protección de refresh token y estados conectado/caído.
- Sincronizar ficha y selección activa; quitar al transporte de desarrollo TCP el papel de fuente de verdad.
- No subir el identificador local que ARR utilice para asignar la ficha al personaje de FFXIV.
- Resolver modo offline y mensajes al usuario para rechazo del servidor, sesión expirada y conflictos.
- Criterio: la ficha se lee/edita desde dos clientes mediante el servidor y no se marca guardada antes de confirmación.

### Milestone 13 — Códigos, relaciones y bloqueo

- Código ARR aleatorio, regeneración/revocación, búsqueda acotada y solicitud con consentimiento.
- Aceptar/rechazar, aceptar por 24 h, bloquear/desbloquear, pausar, quitar pareja y revocar tokens de sesión.
- Pestaña de sincronización con código propio, parejas activas, ficha que cada una expone y solicitudes pendientes.
- Evitar que el código permita login, enumeración y extracción masiva de usuarios.
- Criterio: matriz de estados/expiraciones y pruebas de autorización no permiten que un tercero vea datos.

### Milestone 14 — SignalR de eventos y tiradas autoritativas

- WebSocket autenticado sobre TLS, heartbeats, reconexión con backoff, secuencias, dedupe y límites por sesión.
- Relay solo a parejas autorizadas, con filtros de bloqueo/pausa, presencia elegible y consentimiento de campos.
- Server-side dice RNG, reglas con revisión de perfil, cálculo y evento firmado/identificado por servidor.
- Retransmitir tiradas y cambio de ficha al momento; no escribirlas en DB ni en logs, salvo que un usuario exporte historial localmente.
- Criterio: caídas/reconexiones y clientes incompatibles no duplican tiradas ni filtran eventos a otras parejas.

### Milestone 15 — Panel web administrativo con certificado

- Panel web servido en hostname separado y gated por certificado de cliente mTLS validado por proxy; solo el certificado del operador puede abrir la página o llegar a rutas admin.
- Expiración, revocación y sustitución del certificado; rol/admin separado del login ARR y allowlist IP como defensa adicional opcional.
- Buscar/inspeccionar/editar/borrar cuentas ARR y fichas; ban/unban cuenta o ficha, cerrar sesiones y revocar tokens.
- Monitor live de buffer RAM con request id, código, latencia y estado; expiración y purga en servidor cada 60 segundos. La vista no persiste eventos al recargar.
- Sin logs duraderos de request o acciones administrativas; conservar solo el estado actual de las fichas/cuentas.
- Criterio: sin certificado no se sirve el panel ni responden sus endpoints; los requests expirados ya no existen en el servidor.

### Milestone 16 — Solicitud contextual y presencia de escena

- Solo después de que Dalamud confirme el mecanismo: menú contextual, handshake explícito y resolución inequívoca del destinatario.
- En caso de no poder correlacionar de forma permitida, usar el flujo por código; no aproximar por nombres ambiguos ni recolectar Content ID/Account ID.
- Enviar estado efímero mínimo para “visible conmigo”, sin guardar instancia/localización; cada lado puede ocultarse o pausar.
- TTL, desconexión y expiración limpian automáticamente el estado.
- Criterio: una petición no puede terminar en cuenta equivocada y desaparecer al cortar presencia.

### Milestone 17 — Party temporal opt-in

- Implementar auto-sync solo si política y señales permitidas lo avalan; toggle apagado por defecto y explicación al activarlo.
- El cliente manda estado mínimo y el servidor lo considera no confiable; TTL/lease corto, debounce y no persistencia de party/localización.
- Petición de bienvenida/tutorial informando de la opción sin activarla por el jugador.
- Criterio: salir de party/ocultar presencia/cerrar cliente termina el vínculo; no se crea amistad permanente.

### Milestone 18 — Escala, despliegue y publicación

- Pruebas con carga y duración real, métricas de concurrencia/latencia/RAM/buffer y escalado basado en medición.
- Backups cifrados de PostgreSQL, restauración probada, actualizaciones, rotación de claves, TLS, alertas y procedimiento de incidente/borrado.
- Despliegue staging → beta cerrada → producción; política de privacidad, términos, exportación/borrado y contacto de seguridad.
- Revisar restricciones de Dalamud, preparar D17 `testing/live`, manifest, commit público exacto y disclosure de asistencia de IA.
- Criterio: runbook de operación, recuperación verificada, fuente reproducible/auditable y aprobación de políticas.

La operación inicial programa un reinicio diario del proceso API/relay en baja actividad, con cierre controlado de WebSockets y reconexión del cliente. Se revisa tras medir el tiempo de arranque y uso de RAM; no se reinicia la VM ni PostgreSQL a diario como mecanismo para resolver una posible fuga.

### Deuda del cliente a mantener en paralelo

- Mantener traducciones sincronizadas al sumar UI nueva y revisar manualmente el inglés/japonés/alemán/francés/español.
- Completar acceso externo por IPC solo si se acuerda contrato público y compatibilidad; los slash commands actuales no son IPC.
- Sacar a sistema de reglas versionado la base D&D actual cuando se diseñe el sistema multi-reglas.
- Continuar pruebas visuales, crashes y accesibilidad durante integración remota.

## 9. Riesgos y mitigaciones

| Riesgo | Consecuencia | Mitigación |
|---|---|---|
| No existe IPC general en Lightless/PlayerSync | ARR no hereda sus relaciones automáticamente | Parejas ARR propias; adaptador futuro solo con API pública y permiso. |
| Menú contextual no identifica una sesión ARR de forma segura | Peticiones a una cuenta equivocada o presión a usar IDs sensibles | Aprobación de Dalamud primero; handshake/código, con fallback explícito. |
| Una conexión “online” se confunde con presencia visible | Se comparte ficha fuera de escena | Lease efímero con consentimiento; separar conexión, pareja y presencia local. |
| El cliente envía datos inventados | Perfiles o tiradas alteradas | Validación autoritativa, RNG de servidor, límites y rate limiting; no prometer antifraude total. |
| Logs del reverse proxy/APM persisten sin querer | Filtración de tokens, códigos o fichas | Desactivar body logging y sinks; verificar configuración; buffer de app en RAM. |
| Panel admin queda expuesto por error | Toma de control de usuarios y fichas | Host privado, firewall, MFA/passkey, cuenta admin separada y prueba de exposición. |
| Presupuesto estimado no coincide con carga | Costes inesperados o VPS insuficiente | Empezar simple, medir y confirmar precio, región, IPv4 y backups antes de contratar. |
| Cambios de Dalamud o FFXIV | Mantenimiento frecuente | Aislar las APIs del host, revisar compatibilidad y conservar modo local. |
| Alcance demasiado amplio | MVP nunca termina | Entregar servidor en capas; posponer party y menú contextual si bloquea aprobación. |
## 10. Recomendación de MVP

MVP del servidor: identidad ARR pseudónima, perfiles remotos canónicos, códigos con consentimiento, canal WebSocket central, tiradas calculadas por el servidor y una vista admin privada con buffer de requests volátil. La integración con contexto/party queda para después de revisión de Dalamud. El plugin continúa usable localmente cuando el servidor esté caído, mostrando que esa copia no es la fuente válida hasta aceptar la reconciliación.

## 11. Fuentes consultadas

- [Roleplay Redux (Steam Workshop)](https://steamcommunity.com/sharedfiles/filedetails/?id=3036058836) — atajo, ficha, dados/atributos/habilidades, perks, chat y herramientas RP.
- [Roleplay Redux API (documentación pública)](https://github.com/Totchinuko/apiconan.totchinuko.fr/blob/master/roleplay.md) — API cliente/servidor, modelo de configuración, codex y consejos de rendimiento.
- [Roleplay Redux API downloads](https://github.com/Totchinuko/apiconan.totchinuko.fr/blob/master/api-download.md) — paquetes de API compartida para mods y recursos; evidencia de superficie de integración, no código fuente completo.
- [Roleplay Enhanced (continuación)](https://steamcommunity.com/workshop/filedetails/?id=3744051043) — múltiples personajes RP, bios/consentimiento, dados, LFRP, tablones y puntos de interés.
- [Dalamud: Getting Started](https://dalamud.dev/plugin-development/getting-started/) — plantilla y distribución.
- [Dalamud: Technical Considerations](https://dalamud.dev/plugin-development/technical-considerations/) — ventanas, rendimiento y requisitos/recomendaciones para backend, privacidad, TLS y conexión.
- [Lightless Sync (descripción del plugin)](https://xivkit.com/plugins/lightlesssync/) y [PlayerSync setup](https://docs.playersync.io/docs/setup?open=1st-time-setup) — contexto de sincronización de apariencia/mods; no acreditan por sí mismos un canal genérico para ARR.
- [Slappy & Grabby source repository](https://github.com/CandyAppleUwU/SlappyGrabby) — código publicado con licencia GPL-3.0; su [manifest/repo listing](https://github.com/CandyAppleUwU/SlappyGrabby/blob/main/repo.json) describe sync codes y pares.
- [Slappy & Grabby plugin entry point](https://github.com/CandyAppleUwU/ffxiv-grabby-slappy/blob/main/Plugin.cs) — un repositorio/versión anterior del código documenta explícitamente que la modificación de huesos es local (“nothing is sent to anyone”). Contrastar esa implementación anterior con el manifest actual.
- [LightlessSync client repository](https://github.com/defnotken/LightlessClient) y [LightlessSync source repository](https://github.com/defnotken/LightlessSync) — repositorios públicos localizados; verificar correspondencia con el build vigente antes de tomar sus interfaces como contrato.
- [Lightless setup guide](https://reniguide.carrd.co/) — flujo de conectar al servicio, obtener UID y registrar los UID de amistades.
- [PlayerSync setup](https://docs.playersync.io/docs/setup) y [PlayerSync features](https://docs.playersync.io/docs/features) — UID/syncshells, filtros locales, bloqueos gestionados por servicio y broadcasts; no documentan P2P.
- [Wizards SRD 5.1 (PDF)](https://media.wizards.com/2023/downloads/dnd/SRD_CC_v5.1.pdf) y [SRD 5.2.1](https://www.dndbeyond.com/srd) — contenido de reglas publicado bajo Creative Commons Attribution 4.0; incluir atribución conforme a la licencia.
- [Restricciones de plugins de Dalamud](https://dalamud.dev/plugin-publishing/restrictions/) — límites sobre interacción con servidores del juego, IDs de cuentas ajenas y consulta al equipo si hay dudas.
- [Consideraciones técnicas de plugins](https://dalamud.dev/plugin-development/technical-considerations/) — backend de mantenedor, mínimo de datos, HTTPS/TLS, hostname DNS y recomendaciones de servidor configurable/abierto; adecuación de datos queda sujeta al comité.
- [Política de soporte de .NET](https://dotnet.microsoft.com/en-us/platform/support/policy) y [WebSockets/SignalR en ASP.NET Core](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/websockets?view=aspnetcore-10.0) — .NET 10 LTS y transporte realtime con SignalR/WebSockets.
- [Tipos JSON de PostgreSQL](https://www.postgresql.org/docs/current/datatype-json.html) y [transacciones de MongoDB](https://www.mongodb.com/docs/manual/core/transactions/) — soporte JSON/índices en PostgreSQL y costes/uso de transacciones multidocumento.
- [Declaración de Dalamud sobre Account IDs](https://dalamud.dev/news/2025/01/10/account-ids-and-plugins/) — sensibilidad y riesgo de vincular personajes por cuenta.
- [Proceso de envío D17](https://dalamud.dev/plugin-publishing/submission/), [proceso de aprobación](https://dalamud.dev/plugin-publishing/approval-process/) y [política de uso de IA](https://dalamud.dev/plugin-publishing/ai-policy/) — testing track inicial, commit/fuente verificable y declaración de IA.
- [Repositorios personalizados de Dalamud](https://dalamud.dev/plugin-publishing/custom-repositories/) — el feed de plugins es JSON público por GET y no admite autenticación/autorización.
- [Precios DigitalOcean Droplets](https://www.digitalocean.com/pricing/droplets) — referencia mensual de VM.
- [Precios Amazon Lightsail](https://aws.amazon.com/lightsail/pricing/) y [tabla oficial de bundles Linux con IPv4](https://docs.aws.amazon.com/lightsail/latest/userguide/amazon-lightsail-bundles.html) — planes mensuales, memoria, CPU, disco y transferencia.
- [Precios Vultr](https://www.vultr.com/pricing/) — confirmar precio, región e IPv4 en el configurador vigente antes de contratar.
- [Hetzner Cloud](https://www.hetzner.com/cloud/) — consultar tarifa actual por ubicación/IPv4; las tarifas de anuncios antiguos no son precio garantizado vigente.
- [Anuncio oficial de Hetzner CX22](https://www.hetzner.com/pressroom/new-cx-plans/) — precio y recursos publicados en junio de 2024; solo referencia histórica.
- [Cloudflare Tunnel](https://developers.cloudflare.com/cloudflare-one/networks/connectors/cloudflare-tunnel/) — modelo de conexión saliente para origen privado; evaluar retención del proveedor antes de usarlo con el panel.

## Nota de estado

Este documento fue actualizado el 30 de diciembre de 2026. La documentación pública de Redux permite analizar funciones y patrones de API, pero no hacer una auditoría de su código interno. Las políticas y precios externos cambian; verificar de nuevo al arrancar cada fase. Los precios de proveedor son referencias de lista antes de impuestos y extras.

## Estado de usabilidad y distribución

- Miniwidget compacto, atajo `Ctrl+Shift+R` a Tiradas, primer uso con diálogo de creación, vista principal de tiradas y comandos `/arr`: completado en la milestone 8.
- Localización base a inglés, japonés, alemán, francés y español: completada; nuevas cadenas y correcciones humanas siguen pendientes continuamente.
- API pública IPC y posible integración con Character Select +: pendiente, separada de los slash commands.

## Emparejamiento por código en desarrollo local

El cliente muestra el código personal, las solicitudes entrantes y salientes, los pares activos y los bloqueos en Sincronización. La API admite aceptación permanente o de 24 horas y guarda la pausa individual. SignalR avisa de las invitaciones y aceptaciones. La lista se reconcilia al abrirla y periódicamente mientras se consulta.

## Estado de eventos y autoridad del servidor en develop-local

- El servidor valida la ficha activa, la revisión de las tiradas del plugin y el historial de progresión. La subida añade una característica hasta 20 y una competencia hasta agotar las 18 habilidades. Desde nivel 17 se omite la competencia. La maestría es opcional cada cinco niveles.
- La ventana, los comandos y el widget solicitan las tiradas a la API. SignalR comunica cambios de ficha y resultados a conexiones presentes con permiso. La relación temporal de grupo requiere consentimiento mutuo. La presencia depende de visibilidad recíproca declarada por los clientes.
- Se retiraron la sala TCP, el alojamiento y las opciones de conexión P2P. La configuración conserva preferencias de retrato, asignaciones y fichas locales pendientes de migración. Las fichas confirmadas se reconstruyen desde el servidor.
- Las pruebas locales cubren dos conexiones SignalR, territorio, cambio de ficha, tiradas, pausa, bloqueo y progresión. Falta validar en FFXIV con dos clientes, incluida la separación de instancias del mismo territorio, el widget, los comandos y el chat.
- Pendientes de desarrollo: historial de pares, gestión de sesiones y códigos, recuperación de conflictos y desconexiones, revisión de privacidad y despliegues de integración y producción.

## Actualización de administración, interacción y fichas públicas

- Panel local en un puerto HTTPS separado con certificado de operador. El panel permite buscar cuentas y fichas, editar nombre, clase y edad, banear, cerrar sesiones y eliminar. El monitor mantiene resultados y tiempos en memoria durante un minuto, con un límite de 4096 registros.
- Emparejar ARR desde el menú contextual de un jugador visible. El destinatario puede aceptar, aceptar por 24 horas, rechazar o bloquear. El nombre de rol siempre aparece en la notificación cuando hay una ficha activa.
- Consultar ficha ARR muestra los campos publicados a jugadores con presencia recíproca, incluso sin emparejamiento. Los bloqueos y pausas impiden la consulta. Publicar retrato crea una copia independiente de 192 × 240. Para quitar la copia compartida se usa Retirar retrato público.
- Pendiente de validación dentro de FFXIV con dos clientes. Comprobar menú sobre nombre y personaje, notificaciones, permisos por campo, recorte de retrato y retirada, pausa, bloqueo y cambio de instancia.

## Historial, sesiones y recuperación en develop-local

- Sincronización incluye historial privado desde esta versión, con los últimos 100 encuentros por persona y modalidad, borrado individual del historial propio, rotación de código y renovación con cierre de las demás conexiones. Los encuentros de grupo se registran al detectar presencia mutua con consentimiento. No se reconstruye el pasado.
- La reconexión vuelve a consultar las fichas. Un borrador pendiente permanece en memoria hasta cerrar el plugin. Si también cambian los campos remotos se pide elegir versión antes de guardar o tirar. Si se elimina la ficha remota se ofrece copiar el borrador. Nunca se reenvían tiradas automáticamente.
- Verificación local con checks/Connection.csproj en Windows y checks/Events.csproj en el servidor. Usan cuentas de prueba nuevas en la API local.
- Pendiente en juego con dos clientes: interrumpir la red durante una edición, modificar la misma ficha desde administración, reconectar y probar ambas opciones. Verificar una sola entrega de tiradas y cambios, la salida de grupo y la separación entre instancias de igual territorio.
- Siguientes etapas: IPC para integraciones, revisión de privacidad y requisitos de Dalamud, integración remota, producción y distribución.

## Creación y visibilidad de fichas · beta 0.2.0.3

- El nombre de rol es público también en las fichas anteriores. Se mantienen los requisitos de presencia, pausa y bloqueo de cada consulta. La visibilidad del resto de los campos opcionales se configura por separado.
- Las características parten de 10 con 15 puntos disponibles. Cada paso hasta 8 devuelve un punto. Hasta 13 cada aumento cuesta uno, y pasar a 14 y a 15 cuesta dos por paso. Se debe agotar el presupuesto.
- Pendiente para una próxima milestone de localización de fichas: permitir que el autor guarde y edite versiones independientes del trasfondo y de la descripción pública por idioma. Mostrar la versión disponible en el idioma del lector o el texto original si falta traducción, sin publicar el trasfondo privado.
