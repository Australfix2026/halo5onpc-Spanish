# Preparación launcher oficial

Versión: `0.13.0-es.1-preparacion-launcher-oficial+local.20261129`.
Base: `h5sololauncher-20261129-195106-334-bitacora`, código de `halo5onpc-menu`.

## Interfaz

- Principal, Opciones, los cuatro pasos del asistente y los mensajes usan la misma cabecera, tipografía monoespaciada, separadores y botones de Bitácora.
- Se mantiene la paleta completa de Theme.xaml, incluidos el grafito, el naranja y las casillas verdes.
- Texto base de 14 DIP, textos auxiliares de 13 DIP y encabezados de 20 DIP; controles más amplios y botones con texto ajustable.
- Opciones usa secciones a todo el ancho en lugar de las dos columnas de tarjetas.
- Ventana inicial de 760 × 620 DIP, redimensionable, sin modo de pantalla completa.
- El área útil del monitor limita el tamaño y la posición al abrir, terminar un movimiento, cambiar de DPI o cambiar la configuración de pantallas. Se respeta la barra de tareas.
- Desplazamiento independiente en cada pantalla; Volver, Siguiente y Cerrar quedan fuera del área desplazable.
- Manifiesto PerMonitorV2, redondeo del diseño y ajuste a píxeles físicos. Los controles se dibujan al DPI del monitor.

## Verificación

- Publicación autónoma win-x64 completada con .NET 10.0.404.
- Suite C#: 393/393 aprobadas, incluidas seis pruebas de ajuste de ventana (pantalla pequeña, 200 %, monitores con coordenadas negativas y posición ya válida).
- La prueba EFS necesita ejecutarse con el usuario normal de Windows: dentro del sandbox falló por permisos; fuera del sandbox pasó, igual que toda la suite final.
- 32 renderizados fuera de pantalla: principal, Opciones, herramientas desplegadas, asistente 1–4 y mensaje, con áreas de contenido de 744 × 581 al 100 % y 150 %, 600 × 280 al 200 %, y 450 × 400 al 100 %.
- Se comprueba que los controles caben horizontalmente y que la navegación queda dentro del área visible.
- Los 14 módulos nativos se conservan idénticos mediante comprobación SHA-256 contra la compilación base. No se modificó su código.
- El control interactivo del escritorio fue detenido con Escape. La revisión se completó con renderizados de prueba; no se realizó una nueva prueba de juego.

Los resultados TRX, PNG y resultados.json acompañan la entrega en `06_Pruebas/Reportes/UI-20261129-preparacion-launcher-oficial`.

## Recompilación

Usar el SDK y los paquetes locales de `07_Herramientas`, conservando los módulos nativos de la base en `artifacts/forge-reader-build/Release`. Publicar en una carpeta nueva:

```powershell
dotnet publish src/h5sololauncher -c Release -r win-x64 --self-contained true -o <carpeta-nueva> -p:InformationalVersion=0.13.0-es.1-preparacion-launcher-oficial+local.20261129
dotnet test tests/h5sololauncher.Tests -c Release
dotnet run --project tools/InterfacePreview -c Release -- <carpeta-de-capturas>
```
