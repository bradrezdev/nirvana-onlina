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

## Verificar

```bash
dotnet build
python3 smoke-local.py
```

La prueba crea una partida temporal: modifica datos, entra con dos personajes, verifica combate, botín, entrega única de misión y persistencia tras reiniciar. No toca `saves/`.

## Referencias y alcance

La [documentación comunitaria de Tantra](https://fernandocalmet.github.io/Tantra/) y su [guía de procesos del servidor](https://github.com/FernandoCalmet/Tantra/wiki/Server-Process-Game-Service) sirven para identificar responsabilidades del legado. Para este primer mapa preferimos un solo proceso, un formato de datos propio y un cliente de navegador. No incorporamos binarios, código ni recursos del juego original.

Esta versión solo escucha en **127.0.0.1**. No la expongas mediante proxy, túnel ni redirección de puertos: aún no tiene cuentas de producción, TLS ni herramientas de administración.
