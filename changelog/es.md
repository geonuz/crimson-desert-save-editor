# Registro de cambios

## [Unreleased]

### Novedades

- En la página **Desafíos** ya se pueden completar también los cuatro desafíos de **Sea Legends**.

### Correcciones

- El **Probador** ya no ofrece las cinco armas y escudos de competición de los duelos, una capa sin terminar para Damiane ni el Espíritu animal, que no es equipo.
- En la página **Casa**, los archivos exportados de algunas casas construidas en la 2.07 no se podían volver a importar porque se daban por dañados. Los archivos ya exportados también se pueden importar ahora.

## [1.13.0]

### Novedades

- La nueva página **Probador** de **Personaje** muestra a Kliff, Oongka y Damiane en 3D con la cara, el equipo y los tintes de tu partida. Prueba un conjunto entero o una sola pieza, oculta ranuras, deshaz o rehaz lo probado y tiñe cada parte como en el juego, con su material y su deterioro. **Aplicar a la partida** cambia después tus objetos o crea los que faltan en el inventario. La página **Tinte** se llama ahora **Compartir tintes**. Requiere el juego instalado.
- **Personaje → Compartir tintes:** ahora los tintes se pueden importar también en una partida en la que nunca se ha teñido nada.
- En la página **Mascotas y monturas** puedes cambiar o quitar la rueda, el farol, la bodega de carga y el asiento del conductor de un carro.
- En la página **Casa** ya puedes importar directamente en una casa ya construida con muebles. Los muebles desaparecen y la confirmación indica cuántos colocados desde el inventario no volverán como objetos.

### Correcciones

- La ventana para renombrar de la página **Mascotas y monturas** ya no habla de un mercenario.
- La página **Tienda** ya no muestra como abierta una tienda cerrada. Ahora distingue entre abiertas, cerradas y las que no tienes.
- En la página **Casa**, una casa importada de un archivo `.shimport` podía quedar con los datos de colocación de sus decoraciones alterados cuando el juego volvía a guardar. Para reparar una casa ya importada, importa de nuevo el mismo archivo.

### Otros

- CDSE se inicia y abre las partidas más rápido, y cambiar de pestaña sigue siendo ágil aunque hayas abierto muchas. La descarga ocupa unos 8 MB más.
- **Compartir tintes** muestra ahora el **Deterioro** (0–100), como en el juego, en lugar de un porcentaje de suciedad.

## [1.12.1]

Actualizado para Crimson Desert 2.07.03. Los objetos, muebles, conocimientos y nombres coinciden con el juego, incluidos los muebles del festival de invierno, la Caja de carga a la deriva y las Tiendas del callejón trasero de los contrabandistas, y los compañeros muestran las habilidades de trabajo que añadió la actualización.

### Correcciones

- CDSE comprueba si la partida de destino ha cambiado antes de escribir en `lobby.save`. Al guardar en la misma ranura, se detiene si falta el archivo de sala cargado o si han cambiado datos distintos del contador de números.
- Durante la sincronización o la búsqueda de actualizaciones, ahora se desactivan los botones de configuración que antes no respondían a los clics.

### Otros

- El paquete sin actualizaciones en línea ahora se llama `CDSE-<versión>-windows-x64_manual-update.zip` (antes `-noupdate`), para que el paquete estándar aparezca primero en GitHub.

## [1.12.0]

Actualizado para Crimson Desert 2.07.01, incluida la construcción libre.

### Novedades

- **Misiones principales y Misiones de facción** muestran el progreso por capítulo, región y facción. Si una misión se bloquea, puedes restablecer un punto de control o marcarlo como completado. Haz una copia de seguridad y revisa los cambios antes de continuar. Solo se modifica el diario. Los eventos y las recompensas omitidos no se activan automáticamente.
- El nuevo modo **Edición más allá de los límites del juego** está desactivado de forma predeterminada. Actívalo en **Ajustes → Edición y límites** y elige por separado las opciones que quieras, como recuperar misiones, superar la capacidad de las bolsas o contratar a más de 100 trabajadores invitados.
- En **Ajustes** puedes elegir la vista inicial, cuándo crear copias de seguridad y cuántas conservar. Usa el tema de Windows, previsualiza tus colores o muestra más contenido con una escala del 80 % o 90 %.

### Correcciones

- La **selección de partida** actualiza la versión del juego al sustituir una partida. Si el archivo cambia durante la confirmación, se te pedirá que lo vuelvas a abrir.

### Otros

- Ahora es más rápido cambiar de idioma, abrir la ventana de importación de tintes e importar la distribución de las tiendas.
- **SaveUltimate 1.9.0 o anterior** requiere una actualización manual por una sola vez. Cierra el editor, haz una copia de su carpeta, extrae el ZIP estándar de CDSE en la carpeta original y ejecuta CDSE.exe. A partir de CDSE 1.10.0 puedes actualizar como siempre.

## [1.11.3]

Actualizado para Crimson Desert 2.07.00. Las listas de objetos, muebles, desafíos y colección se ajustan a la actualización (se quitaron los elementos eliminados y se añadieron 24 vallas de DLC al catálogo de muebles), y la sincronización de datos del juego lee las imágenes de los compañeros de una instalación 2.07.00.

### Correcciones

- **Personaje → Tinte:** las partidas de la versión 2.07.00 vuelven a mostrar y aceptar tintes. La actualización renombró un campo de los registros de tinte, así que el editor no podía leerlos y rechazaba aplicarlos.

## [1.11.2]

### Correcciones

- **Objetos → Colección:** el botón Cargar datos vuelve a poder pulsarse; se quedaba desactivado.
- **Objetos → Inventario:** Liberar objeto importante ya no mueve objetos a un inventario sin espacio; como en otras ediciones, avisa de que la bolsa no tiene suficientes ranuras libres.
- **Elegir partida:** un doble clic o mantener Enter ya no empieza a abrir una partida dos veces, y cerrar la ventana mientras se carga ya no muestra un error.
- **Inicio:** una partida pasada al editor al iniciarlo (por ejemplo, soltada sobre CDSE.exe) ahora también se abre en la primera ejecución, tras la sincronización de datos del juego que se ofrece; antes no se abría.
- **Todas las pestañas:** las ventanas con una tabla, como Elegir partida y la búsqueda de objetos, se liberan al cerrarse; el uso de memoria del editor crecía cada vez que se abría una.
- **Actualizar:** cuando una versión nueva no arranca y el editor vuelve atrás, un archivo que retiene otro programa (como un antivirus) ya no impide restaurar los demás; el propio editor podía quedar sin su ejecutable.
- **Objetos → Inventario, Cambio de objeto (recompra), Personaje → Equipo:** al cambiar de idioma, el encabezado de columna Propietario / Tiendas se actualiza al instante en lugar de quedarse en el idioma anterior hasta cambiar de pestaña.
- **Vivienda → Casa:** los diseños con pilares en el borde de la zona de construcción, que sobresalen medio metro como en el juego, ya se pueden importar; antes se rechazaban por quedar fuera de esa zona. Una casa con estructuras fuera de lo que el juego deja construir, o con más de 1.500 objetos colocados (hecha con mods), ahora avisa de que el juego podría volverse inestable sin ese mod y se importa si lo confirmas.
- **Vivienda → Casa:** los diseños `.shimport` con escaleras sin barandilla ya se pueden importar; antes se daban por dañados.

### Otros

- **Vivienda → Casa:** la confirmación de importación es más corta: primero lo que hace toda importación y luego, solo cuando corresponde, un aviso para casas hechas con un mod y las piezas que se omiten. Desaparece la nota bajo los recuentos de la casa.
- **Todas las pestañas:** el editor está optimizado; arranca, cambia de pestaña y lee partidas más rápido.

## [1.11.1]

Actualizado para Crimson Desert 2.06.01. Ahora solo se prueban las partidas de la versión del juego verificada; las partidas 2.x anteriores se siguen pudiendo abrir y editar.

### Otros

- **Actualizar:** la ventana de actualización muestra las notas de la versión con sus títulos, listas y negritas en lugar de texto plano.

## [1.11.0]

### Novedades

- **Vivienda → Catálogo de muebles:** una pestaña nueva muestra todos los muebles del catálogo de muebles del juego (2.06), con su coste de colocación en recursos del campamento y sus estadísticas (Hospitalidad, Tala, Herrería…). Filtra por pestaña, registro o estadística y marca los muebles sin registrar para registrarlos juntos. No hace falta el objeto.
- **Vivienda → Tienda:** exporta la decoración colocada en una tienda a un archivo e impórtala en la misma tienda, en esta partida u otra. Entran como colocadas desde el catálogo de muebles; al recogerlas no se obtiene ningún objeto.
- **Vivienda → Estanque, Jaula de insectos:** pestañas nuevas muestran los peces del estanque del campamento y los insectos de la jaula de insectos, con la ocupación de 30 y el número de criaturas especiales, como en el juego. Añade las especies que el juego admite como objeto, hasta 30 y una de cada criatura especial, o quítalas. El juego tiene que haber puesto uno antes.
- **Mascotas y monturas:** se puede volver a añadir una especie que ya tienes, salvo las que el juego tiene una sola vez, como los caballos legendarios Royler, Rokade y Camora, Fénix o Buque insignia del oriente.
- **PNJ → Mercenarios:** Aplicar el aspecto del equipo da a un mercenario cuerpo a cuerpo o a distancia el aspecto de cualquier casco, armadura, guantes, calzado o capa que pueda llevar. Un objeto tuyo se copia como en el juego y sigue siendo tuyo; si teñiste uno, eliges sus colores o los predeterminados. × quita un aspecto y Restablecer aspecto, todos. Los hombres llevan ropa de hombre y las mujeres, de mujer; los reclutas del festival no cambian de aspecto.
- **Elegir partida:** cada partida muestra la versión del juego que la guardó por última vez. Verde es la versión con la que se comprobó esta versión del editor; amarillo, otra versión, que pide confirmación antes de abrirse; rojo, 1.x, que no se puede abrir.

### Correcciones

- **Vivienda → Casa:** los diseños `.shimport` con una ranura de material vacía ya se pueden importar; antes se daban por dañados.
- **Vivienda → Casa:** los diseños `.shimport` importados ya no ponen papel pintado de habitación en las paredes exteriores, techo sobre terrazas abiertas ni huecos en el suelo lejos de las escaleras.
- **Copia/Restauración:** las copias de una ranura del juego están ahora en una carpeta `backups` común junto a las carpetas de ranura, una carpeta por ranura; el juego las borraba de la carpeta de la ranura cada vez que guardaba allí. Las copias PRISTINE y de lobby también dejan ahora una copia en la carpeta `backups/` del editor, cuyas carpetas se llaman ahora por cuenta y ranura en lugar de un hash. Las copias de los sitios anteriores se trasladan al abrir la partida.
- **Copia/Restauración, Doctor de partidas:** restaurar o reparar ya no indica un fallo cuando no se puede escribir la copia en la carpeta `backups/` del editor, y al restaurar ya no queda en pantalla la partida reemplazada; solo avisa, como al guardar.
- **Todas las pestañas:** copiar claves o una ruta de archivo ya no cierra el editor mientras otro programa ocupa el portapapeles, y un error inesperado muestra ahora su código en lugar de cerrar el editor.
- **Objetos → Inventario:** la bolsa Objetos especiales que 2.06 añadió para las recompensas de DLC y Drops aparece con su nombre en lugar de Almacén 4 y tiene su propio filtro.
- **Conocimiento:** al quitar un conocimiento también se quita el registro de cómo se aprendió; al aprenderlo de nuevo se registra otra vez.
- **Vivienda → Casa:** las estructuras ya no cuentan las casillas de camino. Estructuras y objetos colocados suman ahora el número Colocados del juego, que tiene su propia columna, y los detalles muestran ambos por tipo.
- **Elegir partida:** el menú del clic derecho (Abrir partida, Abrir ubicación del archivo, Copiar ruta del archivo) ya está traducido; salía en inglés en todos los idiomas.

### Otros

- **Vivienda:** el menú Vida ahora se llama Vivienda; sus pestañas son Casa (antes Vivienda), Tienda (antes Negocios), Catálogo de muebles, Estanque y Jaula de insectos.
- **Todas las pestañas:** cuando algo aún no se puede hacer, como añadir a un estanque vacío, editar récords de pesca antes de la primera captura o añadir un mercenario a una partida sin ninguno, el motivo aparece ahora en un recuadro rojo, o azul cuando lo resuelve un botón del editor (como activar antes el terreno). Lo que bloquea toda una pestaña aparece en una franja bajo su encabezado.
- **Archivos:** las casas, los tintes y la decoración de tiendas se exportan ahora como archivos `.cdse`, y al importar uno de otro tipo se indica qué contiene. Los archivos `.suhouse` y `.sudye` ya no se leen.
- **PNJ → Mercenarios:** los detalles muestran la presentación del mercenario bajo la imagen en lugar de la lista de nivel, atributos y habilidades.
- **PNJ → Mercenarios:** el personal de tienda ya no aparece en la lista; no tiene nada que cambiar.

## [1.10.0]

Actualizado para Crimson Desert 2.06.00.

### Novedades

- **SaveUltimate ahora es CDSE** (Crimson Desert Save Editor), con logotipo, colores y fuentes nuevos. El tema predeterminado es CDSE Obsidiana; el anterior sigue disponible como Carbón y oro. Al actualizar desde 1.9.0, el archivo del programa se sigue llamando `SaveUltimate.exe` hasta la siguiente actualización, que lo cambia a `CDSE.exe`. Los códigos de error empiezan ahora por `CDSE-` en lugar de `SU-`; los números no cambian.
- **Historial:** cada cambio aparece a la derecha. Haz clic para volver a ese momento o avanzar de nuevo (Ctrl+Y). Guardar lo conserva.
- **Objetos → Base de datos de objetos:** añade objetos corrientes al inventario, de un tipo o de varios a la vez. Primero se ven las ranuras que ocupan; no se pueden añadir objetos de misión, llaves ni documentos.
- **Inventario:** al subir la cantidad de un objeto que no se apila, como el equipo, se añaden otras tantas copias con la misma mejora, engarces y tinte.
- **Equipo:** cada engarce muestra su equipo con imagen, como el de las mascotas, y el selector solo lista el equipo del Abismo compatible, cada uno con lo que hace: el valor de un equipo de atributo (Ataque +2, Velocidad de movimiento +4 %) o el efecto de uno de habilidad, y la descripción del juego al pasar el ratón. Las listas de objetos ya no tienen la columna Ranura.
- **Nuevo menú Mascotas y monturas:** añade y elimina mascotas, caballos, monturas especiales, carros y veleros. Un velero llega con su vela y su cañón. Al eliminar una mascota o montura también se borra su equipo. Si algo no se puede eliminar, se muestra el motivo: es el principal, lo nombra una misión o lleva carga.
- **Mascotas y monturas → Equipo:** cambia el equipo de mascotas, caballos, monturas especiales, veleros y A.T.A.G., incluidos los cañones de barco y las armas de A.T.A.G. Se crea nuevo y reemplaza lo que llevaba.
- **Personaje → Tinte:** mira el color, tinte, material y suciedad de cada parte. Exporta una selección o el conjunto de Kliff, Oongka o Damiane a un archivo o como código para pegar en un mensaje, e importa cualquiera de los dos. En cada entrada, elige cuál de tus objetos recibe el tinte, con dónde está, su mejora y su tinte actual, o crea uno nuevo ya teñido.
- **Vida → Vivienda:** gira 180° toda una casa de construcción libre.

### Correcciones

- Al seleccionar una celda ya no se corta su texto.
- Conocimiento: el nivel ya no queda vacío al aplicarlo.
- Todos los mercenarios muestran un retrato del rostro encuadrado como en la lista de mercenarios del juego; los 46 que no tenían imagen ya la tienen.
- Habilidades: Pesca de objetos ya no aparece; parece que aún no está en el juego.

### Otros

- Nuevo menú Personaje con equipo, habilidades y tinte.
- Las imágenes de mascotas, monturas y peces son más grandes, sin fondo y distintas por color.
- Mascotas y monturas ya no muestra ganado, peces capturados ni datos internos.
- Menos botones, dos por fila; lo poco frecuente está en el menú ⋯.
- Todas las ventanas usan la barra de título del editor.
- Las imágenes del juego sincronizadas ocupan alrededor de un tercio del espacio en disco (590 MB → 195 MB) y la sincronización es más rápida. El primer inicio tras actualizar vuelve a sincronizar una vez.

## [1.9.0]

### Novedades

- **Vida → Vivienda:** activa las parcelas del DLC y exporta o importa casas.
- **PNJ → Mascotas y monturas:** reordena los barcos.
- **Francés, alemán, español y portugués de Brasil.**
- Las notas de actualización aparecen en el idioma del editor.

### Correcciones

- Conocimiento: «Aprendido por» mostraba «Sin registro» justo después de abrir una partida.
- Restaurar una copia ahora también deja una copia en la carpeta `backups/` del editor.

### Otros

- La ayuda de las pestañas es más clara. La ayuda de Copia/Restauración indica que cada partida conserva sus 10 copias más recientes.
