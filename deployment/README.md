# Nirvana en línea

Una URL y un navegador para el jugador. Vercel publica `wwwroot` y reenvía `/api/*` al contenedor con .NET. Supabase Auth identifica al jugador y Postgres conserva sus personajes. Mantén **una sola réplica** del contenedor: el estado vivo del mapa, enemigos y jugadores conectados reside en esa instancia. No se requiere Wine, C ni instalar una aplicación en el dispositivo del jugador.

## Preparación

1. Usa un Supabase exclusivo de Nirvana. Las migraciones `20261219024400` (personajes) y `20261219024958` (técnicas y parámetros) ya están aplicadas en `nirvana_db`; no las repitas ahí. Aplícalas en orden solo si preparas otro entorno exclusivo de Nirvana. En Auth configura la URL final del sitio y permite esa misma URL como redirección de confirmación; conserva la verificación por correo. Configura el envío de correo para las cuentas de prueba antes de abrir registros.
2. Despliega el Dockerfile desde la raíz en un anfitrión de contenedores con HTTPS, **una réplica sin escalado a cero y sin solapamiento de versiones**. Sirve `GET /healthz` como chequeo de arranque. Usa una región cercana a tu Supabase. El servidor carga las partidas al arrancar; si el guardado falla, la acción responde con error. Añade las variables como secretos cuando corresponda:

   | Variable | Valor |
   | --- | --- |
   | `NIRVANA_HOSTED` | `true` |
   | `NIRVANA_PORT` | Puerto interno, por defecto 8080 en Docker |
   | `NIRVANA_PUBLIC_ORIGIN` | Origen HTTPS del sitio en Vercel, sin ruta ni comodines |
   | `NIRVANA_BACKEND_ORIGIN` | Origen HTTPS del contenedor, sin ruta |
   | `NIRVANA_SUPABASE_URL` | URL HTTPS del proyecto exclusivo de Nirvana |
   | `NIRVANA_SUPABASE_PUBLISHABLE_KEY` | API key `sb_publishable_…` |
   | `NIRVANA_SUPABASE_SECRET_KEY` | Secreto del servidor `sb_secret_…`; nunca incluir en Vercel, HTML, código ni chat |

3. Conecta el repositorio a Vercel con la raíz del repo. Copia `deployment/vercel.example.json` a `vercel.json` y reemplaza `HOST-DE-API` por el dominio del contenedor. La sesión usa una cookie HTTPS de origen único: prueba desde el dominio configurado, no desde una URL Preview arbitraria.
4. Prueba antes de anunciar: registra y confirma dos correos de prueba, crea un personaje por cuenta y verifica que se vean en el mismo mapa. Combate, guarda progreso, reinicia el contenedor y comprueba la recuperación desde otro dispositivo. Verifica que las cuentas no vean ni puedan controlar personajes ajenos. No publiques el anfitrión de Windows 7 ni el modo local.

## Pruebas locales

En `src/NirvanaOnline.Server.Host`, ejecuta `dotnet build`, `python3 smoke-local.py`, `python3 smoke-techniques.py` y `python3 smoke-hosted.py`. La última prueba requiere OpenSSL, simula las respuestas de Supabase por HTTPS y nunca consulta el proyecto real. Comprueba inicio/cierre de sesión, cookie, usuarios separados, persistencia tras reiniciar y que un fallo de guardado no cambie el progreso en memoria.

## Alcance y límites

- Modo local sin cambios para el jugador, con archivo JSON. Modo alojado separado: las partidas locales no se transfieren automáticamente a cuentas nuevas.
- La sesión web caduca como máximo en una hora; vuelve a iniciar sesión para recuperar tus personajes. No hay cuentas de administrador, recuperación de contraseña, correo personalizado ni moderación en este primer paso.
- Límite de 500 personajes de prueba y cinco por cuenta. Prueba primero con un grupo pequeño. Todavía falta verificar carga, latencia, alta disponibilidad y un despliegue real de Vercel con el contenedor.
- El CRUD público directo sobre la tabla está deshabilitado. No debilites RLS ni conviertas el navegador en autoridad de combate para ahorrar un servidor.
