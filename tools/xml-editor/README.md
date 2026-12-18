# Editor XML de Tantra

1. Descarga `editor-xml.html` y ábrelo en tu navegador. No hace falta instalar nada ni subir el XML.
2. Abre un archivo SpreadsheetML 2003, como `TantraParam.xml`. También puedes usar `ejemplo.xml` para practicar; es ficticio.
3. Elige una hoja y busca por ID o valor. Selecciona una celda editable, aplica el cambio y guarda la copia.
4. Reabre la copia para verificarla. El original no se sobrescribe.

## Alcance

- Límite de 30 MiB por archivo. Edita celdas existentes de texto, número y booleano; la primera fila de cada hoja se usa como encabezado.
- No agrega ni borra filas o columnas. Las fórmulas, fechas, posiciones vacías sin celda y datos con estructura interna son de solo lectura. No recalcula fórmulas.
- No usa el esquema de cuatro hojas del importador SQLite. Enumera todas las hojas e interpreta índices dispersos de filas y columnas. Antes de descargar, vuelve a leer el resultado y comprueba que la estructura concuerde con el documento editado.
- El resultado es XML en UTF-8, no una copia idéntica byte a byte. Puede variar la representación de prefijos y saltos de línea, sin cambiar la estructura XML. No convierte a `.tpa`, no ejecuta el servidor y no valida reglas de juego entre hojas.
- Pruebas con datos ficticios: abrir, buscar, editar, descargar y reabrir en Chromium a 390 y 1440 px; validación de tipos y conservación de fórmulas, hojas y metadatos en pruebas de DOM. Pendiente verificar con archivos originales de cada parche.
