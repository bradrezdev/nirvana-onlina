# Nirvana Online: prealfa local

RPG web 2D con arte en píxeles original. La persona que juega usa únicamente el navegador: el mapa, las texturas y los personajes se dibujan con Canvas y JavaScript. No necesita instalar .NET, Wine ni una app nativa. El equipo que **aloja** la partida ejecuta el servidor C#/.NET; conserva las reglas y la partida para que todos vean el mismo mundo. No se necesita el ejecutable de Tantra, DLL, SQL ni recursos externos.

## Jugar

En el equipo anfitrión instala el SDK de .NET 8 si no lo tienes. Desde la raíz del repo:

```bash
cd src/NirvanaOnline.Server.Host
dotnet run
```

Abre **http://127.0.0.1:5080**. Crea un personaje y habla con Iria, cerca del punto de entrada. Abre una segunda pestaña y crea otro personaje para ver ambos en el valle. Si la pestaña ya muestra el mismo personaje, usa «Cambiar personaje». WASD/flechas o botones para moverte; Espacio para atacar, Q para usar la habilidad de tu clase, R para tu técnica de arma y E para hablar. También puedes tocar un enemigo para atacarlo.

El navegador conserva la llave de cada personaje en este origen (mismo puerto y host). El servidor conserva los personajes en `saves/characters.json`. Si se borran las llaves del navegador, no hay recuperación en esta prealfa. Copia la carpeta `saves` con el servidor detenido para conservar una copia local. Los enemigos se reinician al reiniciar el servidor.

## Arma tu propia combinación

Elige altura, peinado y tono de piel. No influyen en combate. Hay ocho clases y cuatro armas iniciales: espada, guantes, arco y bastón. Todas las clases pueden equipar cualquiera de ellas y activar un escudo como apoyo. El escudo reduce el daño recibido, a cambio de un golpe básico más débil y un ritmo ligeramente más lento. Cambia de arma en el panel de equipo; para probar otra clase o redistribuir atributos, regresa junto a Iria.

| Clase | Habilidad inicial |
| --- | --- |
| Bárbaro | **Tajo brutal:** mayor daño cercano con fuerza. |
| Tanque | **Bastión:** amortigua los próximos dos contragolpes. |
| Asesino | **Punto ciego:** golpe cercano certero con agilidad. |
| Arquero | **Disparo certero:** alcance de hasta cuatro casillas, escala con agilidad. |
| Peleador | **Golpe de quiebre:** ataque cercano que amortigua el contragolpe. |
| Curador | **Luz vital:** cura al aliado herido más cercano; si no hay uno a tu alcance, te cura a ti. |
| Hechicero | **Chispa arcana:** golpe a distancia que escala con intelecto. |
| Invocador | **Llamar al familiar:** el espíritu potencia tus próximos dos golpes acertados, incluso con espada o guantes. |

Empiezas con 4 puntos libres y ganas 2 por nivel. Salud suma 3 de vida máxima por punto; fuerza potencia la espada y habilidades físicas; agilidad potencia guantes y arco y mejora la evasión y el acierto contra enemigos que esquivan; intelecto potencia bastón, magia, curación y al familiar. El daño y las bonificaciones tienen rendimientos decrecientes después de 10 en un atributo, la evasión se limita al 30 % y ninguna estadística supera 30 puntos. Estos son valores iniciales de prealfa, no balance competitivo validado. Roca y agua bloquean ataques a distancia.

Consulta la [guía de técnicas de arma, TP y parámetros](../../docs/nirvana-combat.md).

## Editar y extender

| Qué quieres cambiar | Dónde |
| --- | --- |
| Mapa y terreno, punto inicial, monstruos, aparición, daño, XP, botín y parámetros de misión | `world.json` |
| Movimiento, combate, progresión, guardado y lógica de misión | `LocalWorld.cs` |
| Estructura y validación de parámetros del mundo | `WorldDefinition.cs` |
| Clases, armas y fórmulas de atributos | `Progression.cs` |
| Paleta, sprites y texturas de pixel art | `wwwroot/pixel.js` |
| Controles, cámara y estilos del navegador | `wwwroot/` |
| HTTP, endpoints y restricción a red local | `Program.cs` |

Mapa: `.` tierra, `s` camino, `#` roca, `~` agua. Las coordenadas empiezan en cero, desde la esquina superior izquierda. Reinicia el servidor tras editar el JSON. Puedes usar `NIRVANA_WORLD` para elegir otro archivo, `NIRVANA_SAVE` para otra partida y `NIRVANA_PORT` para otro puerto. Usa un archivo de guardado por proceso. Cambios en fórmulas de niveles o misión pueden afectar los personajes existentes; prueba con una partida separada.

El servidor aplica colisiones, distancia del combate, enfriamientos, botín y recompensa. El navegador solo envía intenciones. Se sincroniza por HTTP; no hay zonas remotas, economía, cuentas públicas, IA de persecución ni PvP. No se ha conectado el importador de XML a esta prealfa: `world.json` no es una conversión de esos archivos.

## Usar el terreno original de Jina1st

1. Descarga [`TerrainTex.hpk` de Jina1st](https://github.com/bradrezdev/tantraLevel/blob/main/PerfectTantraAlakshmi/resource/map/Jina1st/TerrainTex.hpk) desde TantraLevel.
2. Pon el archivo sin renombrarlo en `src/NirvanaOnline.Server.Host/textures-local/`. También puedes apuntar `NIRVANA_JINA_TERRAIN` directamente al HPK en tu copia de TantraLevel en la misma máquina.
3. Reinicia `dotnet run` y abre **http://127.0.0.1:5080/?terreno=local**. El cliente debe decir **Terreno original de Jina1st**.

Nirvana lee localmente las 16 secciones DDS del paquete, sin extraer ni duplicar archivos. Si no está el paquete válido de **Jina1st**, conserva las texturas manuales o el dibujo provisional. El aspecto del terreno es de Tantra; el mapa de colisiones y la simulación siguen siendo los de Valle del Alba. No se importan el mapa 3D, los modelos ni las reglas del cliente original.

## Texturas locales de terreno

Valle del Alba puede dibujar el suelo con archivos que tengas en tu PC. No requiere cambiar `world.json`, ni subir los archivos al repositorio o a un servicio externo.

1. Crea `textures-local` dentro de `src/NirvanaOnline.Server.Host`, junto a `world.json`, o apunta `NIRVANA_TEXTURES` a una carpeta externa.
2. Copia texturas de **terreno** que puedas usar y nómbralas `grass.dds` (pasto), `path.dds` (sendero), `rock.dds` (roca) y `water.dds` (agua). La extensión también puede ser `.png`, `.webp`, `.jpg` o `.jpeg`. Es suficiente añadir una; las demás conservan el dibujo provisional.
3. Abre **http://127.0.0.1:5080/?terreno=local**. Encima del mapa verás cuántas texturas cargaron y los nombres de las que no se pudieron abrir.

Límites: 8 MiB por archivo y hasta 2048 × 2048 píxeles. DDS 2D: DXT1/3/5 y RGB/RGBA de 24/32 bits con canales de 8 bits. Para otro formato DDS o un recurso empaquetado como `.tmx`, usa una copia ya exportada a PNG; Nirvana no desempaqueta esos archivos. Si hay dos extensiones para un mismo nombre, se prefiere PNG, luego WebP, JPG, JPEG y por último DDS.

`ClientRes1.xml` referencia recursos del cliente; una textura de arma, monstruo o personaje requiere su modelo y coordenadas UV, no es un sprite. Esta función no importa mapas ni modelos de Tantra, y solo cambia el aspecto del mapa 2D de Nirvana. La carpeta `textures-local` se ignora en Git y el servidor de prealfa sigue limitado a localhost.

## Verificar

```bash
dotnet build
python3 smoke-local.py
```

La prueba crea una partida temporal: modifica datos, entra con dos personajes, verifica combate, botín, entrega única de misión, 32 combinaciones clase/arma (con escudo), puntos, alcance, enfriamientos y persistencia de partidas nuevas y anteriores tras reiniciar. No toca `saves/`.

## Referencias y alcance

La [documentación comunitaria de Tantra](https://fernandocalmet.github.io/Tantra/) y su [guía de procesos del servidor](https://github.com/FernandoCalmet/Tantra/wiki/Server-Process-Game-Service) sirven para identificar responsabilidades del legado. Para este primer mapa preferimos un solo proceso, un formato de datos propio y un cliente de navegador. No incorporamos binarios, código ni recursos del juego original.

Esta versión solo escucha en **127.0.0.1**. Dos pestañas pueden compartir una partida en el mismo equipo; otros equipos todavía no tienen una URL pública para jugar. Para un lanzamiento web, faltan cuentas, una base de datos respaldada y un despliegue HTTPS. No expongas el anfitrión local mediante proxy, túnel ni redirección de puertos.
