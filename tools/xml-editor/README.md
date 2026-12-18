# Editor XML de Tantra

1. Descarga `editor-xml.html` y ábrelo en tu navegador. No hace falta instalar nada ni subir el XML.
2. Abre un archivo SpreadsheetML 2003, como `TantraParam1.xml`. También puedes usar `ejemplo.xml` para practicar; es ficticio.
3. Elige una hoja y busca por ID o valor. Selecciona una celda editable, aplica el cambio y guarda la copia.
4. Reabre la copia para verificarla. El original no se sobrescribe.

## Alcance

- Límite de 48 MiB por archivo. Edita celdas existentes de texto, número y booleano; la primera fila de cada hoja se usa como encabezado.
- No agrega ni borra filas o columnas. Las fórmulas, fechas, posiciones vacías sin celda y datos con estructura interna son de solo lectura. No recalcula fórmulas.
- No usa el esquema de cuatro hojas del importador SQLite. Enumera todas las hojas e interpreta índices dispersos de filas y columnas. Antes de descargar, vuelve a leer el resultado y comprueba que la estructura concuerde con el documento editado.
- El resultado es XML en UTF-8. Conserva el texto fuente fuera de las celdas editadas, salvo la declaración de codificación cuando corresponda. No convierte a `.tpa`, no ejecuta el servidor y no valida reglas de juego entre hojas.
- Pruebas con datos ficticios: abrir, buscar, editar, descargar y reabrir en Chromium a 390 y 1440 px; validación de tipos y conservación de fórmulas, hojas y metadatos en pruebas de DOM.

## Archivos de Perfect Tantra

La carpeta de referencia es [XML Limpios en tantraLevel](https://github.com/bradrezdev/tantraLevel/tree/main/Archivos%20Perfect%20Tantra/XML%20Limpios). Estos archivos limpios son **entradas editables del legado**, no el código fuente del juego.

| Archivo | Para qué se usa | Estado de la prueba |
| --- | --- | --- |
| [`TantraParam1.xml`](https://github.com/bradrezdev/tantraLevel/blob/main/Archivos%20Perfect%20Tantra/XML%20Limpios/TantraParam1.xml) | Parámetros de combate, habilidades, armas, armaduras y monstruos. | 13 hojas, archivo de 37 MiB. Edición y reapertura de una copia de `Monster` comprobadas. |
| [`fxPC.xml`](https://github.com/bradrezdev/tantraLevel/blob/main/Archivos%20Perfect%20Tantra/XML%20Limpios/fxPC.xml) | Efectos de personajes y monstruos; el libro también referencia modelos, animaciones, texturas y sonidos. | 9 hojas. Edición y reapertura de una copia de `PCSkill` comprobadas. |
| [`ClientRes1.xml`](https://github.com/bradrezdev/tantraLevel/blob/main/Archivos%20Perfect%20Tantra/XML%20Limpios/ClientRes1.xml) | Referencias a recursos del cliente, como códigos y archivos de texturas. No contiene por sí solo las texturas. | 52 hojas. Edición y reapertura de una copia de `MonTex` comprobadas. |
| [`HTSSetting.xml`](https://github.com/bradrezdev/tantraLevel/blob/main/Archivos%20Perfect%20Tantra/XML%20Limpios/HTSSetting.xml) | Ajustes globales: distribución de botín, grupos de objetos y curva de experiencia, entre otros. Hojas verificadas: `ItemRateByMonLevel`, `ItemGroup` y `LevelUp`. | 25 hojas. Edición y reapertura de una copia de `ItemByLevel` comprobadas. |

El editor ya no reconstruye el libro al guardar: localiza la posición del valor y cambia solo el texto de esa celda. Así conserva también las declaraciones de espacios de nombres de notas y metadatos de Excel. Para las cuatro copias verificadas, una comparación de bytes confirmó que nada cambió fuera de la celda editada. Los archivos fuente no se copiaron a este repositorio.

Esto no valida que los binarios viejos de Tantra acepten el XML modificado ni importa estas tablas a Valle del Alba. Para Nirvana, el primer importador útil sería uno que tome parámetros de experiencia y botín explícitamente elegidos y los traduzca a su propio modelo de datos; las referencias de efectos y texturas siguen siendo otra integración.
