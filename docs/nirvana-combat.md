# Nirvana · Técnicas de arma y parámetros

## Probar

Crea un personaje con cualquier arma. Elige una técnica inicial; junto a Iria puedes equipar otra sin cambiar de arma. **Q** sigue siendo la habilidad de clase. Usa **R** o el botón con el nombre de tu técnica de arma. Para técnicas ofensivas puedes seleccionar un enemigo en el mapa; sin selección, se intenta el enemigo más cercano dentro del alcance. Una técnica de arma no activa efectos sobre aliados. La curación de la clase Curador es un sistema aparte y sigue funcionando.

- **TP**: cada técnica consume TP; el medidor se recupera con el tiempo. Las técnicas tienen duración y enfriamiento medidos en el servidor.
- **Afinidades**: solo la clase Hechicero puede imbuir fuego, hielo o trueno. Para veneno elige una tradición Druka, Karya, Nakayuda o Vidya. La tradición no limita la clase, el arma ni el aspecto. Un invocador puede elegir Druka y usar guantes con veneno, sin obtener magia elemental.
- **Control**: por defecto preferimos empujar, jalar o ralentizar. Empuje y gancho mueven solo una casilla y no atraviesan obstáculos. Root y ceguera no impiden atacar. El Tanque tiene un aturdimiento de 650 ms y el Hechicero un sueño de 850 ms que termina al recibir un golpe. Ambos comparten una protección del objetivo de 30 s: alternar técnicas o atacantes no permite encadenarlos contra ese enemigo.
- **Daño en el tiempo**: sangrado, veneno y drenaje aplican pulsos. Los efectos iguales se refrescan sin duplicar pulsos. Fuego, hielo y trueno añaden daño mágico a un golpe básico del Hechicero; en esta prealfa comparten coeficiente. Los contragolpes mágicos de los centinelas consumen TP. No hay PvP: «enemigo» significa monstruo de la zona.
- **Persistencia**: se conservan tradición, técnica, TP y progreso. Enfriamientos y efectos temporales pertenecen al combate activo; no se restauran tras reiniciar el anfitrión. Los números son una base de prealfa, no balance competitivo probado.

## Parámetros medidos en Supabase

- `nirvana_characters` sigue siendo la partida autoritativa.
- `nirvana_character_parameters` refleja cada guardado mediante un trigger: nivel, XP, HP/TP actuales y máximos, cuatro chakras, ataque, probabilidad crítica, acierto de referencia (enemigo con 18 de evasión), evasión, defensa, resistencia mágica e intervalos de ataque/movimiento. La proyección guarda valores base; los efectos activos se calculan en el mundo y se muestran en el navegador. Datos avanzados de partidas anteriores se llenan cuando el personaje guarda con la nueva versión.
- `nirvana_weapon_techniques` conserva las 47 definiciones (objetivo, categoría, afinidad, magnitud, duración, costo TP, enfriamiento, alcance). En modo alojado el servidor lee esta tabla al arrancar. En local la semilla equivalente es `weapon-techniques.json`. Edita cantidades con una migración y reinicia el anfitrión. Los límites de seguridad del balance y afinidad se verifican en código.
- Las tablas mantienen RLS; los usuarios de navegador no obtienen acceso directo. El servidor puede leer el catálogo pero no modificarlo.

## Aprendizaje

Se reutilizaron el servidor autoritativo, el límite de una réplica, el guardado que ya se probó y el cliente web. Evitamos duplicar la lógica de combate en JavaScript, acumular el mismo efecto varias veces y escribir cambios temporales en la base como si fueran permanentes. Al publicar, falta jugar con latencia real y ajustar TP, tiempos y resistencia con jugadores, no solo con pruebas automatizadas.
