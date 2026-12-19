# Valle del Alba · Demo individual de navegador

Esta edición no llama a .NET, Supabase ni a ningún otro servicio de juego. El reloj, el combate, los efectos, el TP y el guardado se ejecutan en JavaScript en el dispositivo. No es multijugador y sus partidas se conservan solo en el navegador/origen donde se crean. Borrar los datos del sitio borra las partidas de ese navegador.

```sh
python3 solo/build.py /tmp/nirvana-solo
node solo/test.cjs /tmp/nirvana-solo
```

Publica el contenido de esa carpeta como archivos estáticos para usarlo desde cualquier dispositivo. No requiere instalar un servidor para quien juega. El Python usado en la compilación solo copia y empaqueta archivos; no forma parte de la demo publicada.

## Lo que se reutiliza

- Mapa, paleta, sprites de pixel art, pantalla de creación, controles del navegador, clases, armas y catálogo versión PR #13.
- La demo usa un adaptador local con el mismo contrato de datos que el cliente en línea. `solo/build.py` conserva el `wwwroot` original y empaqueta una copia para el modo individual.
- Completa la misión de Iria (dos Brotes), sube de nivel y cambia de equipo o técnica en el refugio. El catálogo de 47 técnicas conserva restricciones elementales y de veneno.
- La demo no migra partidas de Supabase ni escribe en ellas. No reutilices `solo/engine.js` como autoridad para un mundo multijugador: la lógica en el navegador y sus datos son editables por quien juega. Las partidas y las reglas de red deben validarse en un servidor.
