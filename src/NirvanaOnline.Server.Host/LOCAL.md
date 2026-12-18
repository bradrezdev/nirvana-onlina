# Nirvana Online: prealfa local

Cliente web 2D y servidor C# independiente. No se necesita Tantra.exe, DLL, mapas, SQL ni datos del juego original. Los gráficos de esta prueba se dibujan en Canvas y los datos de ejemplo son propios.

## Jugar

Instala el SDK de .NET 8 si no lo tienes. Desde la raíz del repo:

```bash
cd src/NirvanaOnline.Server.Host
dotnet run
```

Abre **http://127.0.0.1:5080**. Crea un personaje y habla con Iria, cerca del punto de entrada. Abre una segunda pestaña y crea otro personaje para ver ambos en el valle. Si la pestaña ya muestra el mismo personaje, usa «Cambiar personaje». WASD/flechas o botones para moverte; Espacio para atacar y E para hablar, o toca un enemigo cercano.

El navegador conserva la llave de cada personaje en este origen (mismo puerto y host). El servidor conserva los personajes en `saves/characters.json`. Si se borran las llaves del navegador, no hay recuperación en esta prealfa. Copia la carpeta `saves` con el servidor detenido para conservar una copia local. Los enemigos se reinician al reiniciar el servidor.

## Editar y extender

| Qué quieres cambiar | Dónde |
| --- | --- |
| Mapa y terreno, punto inicial, monstruos, aparición, daño, XP, botín y parámetros de misión | `world.json` |
| Movimiento, combate, progresión, guardado y lógica de misión | `LocalWorld.cs` |
| Estructura y validación de parámetros del mundo | `WorldDefinition.cs` |
| Dibujos, controles, distribución y estilos | `wwwroot/` |
| HTTP, endpoints y restricción a red local | `Program.cs` |

Mapa: `.` tierra, `s` camino, `#` roca, `~` agua. Las coordenadas empiezan en cero, desde la esquina superior izquierda. Reinicia el servidor tras editar el JSON. Puedes usar `NIRVANA_WORLD` para elegir otro archivo, `NIRVANA_SAVE` para otra partida y `NIRVANA_PORT` para otro puerto. Usa un archivo de guardado por proceso. Cambios en fórmulas de niveles o misión pueden afectar los personajes existentes; prueba con una partida separada.

El servidor aplica colisiones, distancia del combate, enfriamientos, botín y recompensa. El navegador solo envía intenciones. Se sincroniza por HTTP; no hay zonas remotas, economía, cuentas públicas, IA de persecución ni PvP. No se ha conectado el importador de XML a esta prealfa: `world.json` no es una conversión de esos archivos.

## Usar el terreno original de Jina1st

1. Descarga [`TerrainTex.hpk` de Jina1st](https://github.com/bradrezdev/tantraLevel/blob/main/PerfectTantraAlakshmi/resource/map/Jina1st/TerrainTex.hpk) desde TantraLevel.
2. Pon el archivo sin renombrarlo en `src/NirvanaOnline.Server.Host/textures-local/`. También puedes apuntar `NIRVANA_JINA_TERRAIN` directamente al HPK en tu copia de TantraLevel en la misma máquina.
3. Reinicia `dotnet run` y recarga el juego. El cliente debe decir **Terreno original de Jina1st**.

Nirvana lee localmente las 16 secciones DDS del paquete, sin extraer ni duplicar archivos. Si no está el paquete válido de **Jina1st**, conserva las texturas manuales o el dibujo provisional. El aspecto del terreno es de Tantra; el mapa de colisiones y la simulación siguen siendo los de Valle del Alba. No se importan el mapa 3D, los modelos ni las reglas del cliente original.

## Texturas locales de terreno

Valle del Alba puede dibujar el suelo con archivos que tengas en tu PC. No requiere cambiar `world.json`, ni subir los archivos al repositorio o a un servicio externo.

1. Crea `textures-local` dentro de `src/NirvanaOnline.Server.Host`, junto a `world.json`, o apunta `NIRVANA_TEXTURES` a una carpeta externa.
2. Copia texturas de **terreno** que puedas usar y nómbralas `grass.dds` (pasto), `path.dds` (sendero), `rock.dds` (roca) y `water.dds` (agua). La extensión también puede ser `.png`, `.webp`, `.jpg` o `.jpeg`. Es suficiente añadir una; las demás conservan el dibujo provisional.
3. Recarga la página. Debajo del mapa verás cuántas texturas cargaron y los nombres de las que no se pudieron abrir.

Límites: 8 MiB por archivo y hasta 2048 × 2048 píxeles. DDS 2D: DXT1/3/5 y RGB/RGBA de 24/32 bits con canales de 8 bits. Para otro formato DDS o un recurso empaquetado como `.tmx`, usa una copia ya exportada a PNG; Nirvana no desempaqueta esos archivos. Si hay dos extensiones para un mismo nombre, se prefiere PNG, luego WebP, JPG, JPEG y por último DDS.

`ClientRes1.xml` referencia recursos del cliente; una textura de arma, monstruo o personaje requiere su modelo y coordenadas UV, no es un sprite. Esta función no importa mapas ni modelos de Tantra, y solo cambia el aspecto del mapa 2D de Nirvana. La carpeta `textures-local` se ignora en Git y el servidor de prealfa sigue limitado a localhost.

## Verificar

```bash
dotnet build
python3 smoke-local.py
```

La prueba crea una partida temporal: modifica datos, entra con dos personajes, verifica combate, botín, entrega única de misión y persistencia tras reiniciar. No toca `saves/`.

## Referencias y alcance

La [documentación comunitaria de Tantra](https://fernandocalmet.github.io/Tantra/) y su [guía de procesos del servidor](https://github.com/FernandoCalmet/Tantra/wiki/Server-Process-Game-Service) sirven para identificar responsabilidades del legado. Para este primer mapa preferimos un solo proceso, un formato de datos propio y un cliente de navegador. No incorporamos binarios, código ni recursos del juego original.

Esta versión solo escucha en **127.0.0.1**. No la expongas mediante proxy, túnel ni redirección de puertos: aún no tiene cuentas de producción, TLS ni herramientas de administración.
