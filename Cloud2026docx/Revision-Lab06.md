# Revisión del Lab 6 · Cloud2026

**Resultado:** implementación parcial. El catálogo y la lógica de Cloud Save están en el proyecto. Faltan la presentación de saldos e inventario en la interfaz, la concordancia de identificadores y la comprobación actual del Dashboard.

Revisión del 30 de noviembre de 2026. Se contrastó el procedimiento de la guía (pp. 3–20) con los archivos de Cloud2026 y su escena activa, `MainFlow`.

| Paso | Estado | Evidencia y pendientes |
|---|---|---|
| 1. Base del laboratorio anterior | Presente | `GameBootstrap` integra Authentication, Remote Config y Cloud Save. La escena `MainFlow` tiene login anónimo automático habilitado y llama a la carga de economía al arrancar. |
| 2. Catálogo económico | Presente en el asset local | La llave JSON `catalogo_economia` define ORO (blanda, inicial 500) y GEMAS (dura, inicial 10), ambas con tope 999999. El cliente usa la configuración obtenida mediante `FetchConfigsAsync`. No se encontró la plantilla de diseño completada. Falta confirmar la publicación actual. |
| 3. Ítems y compatibilidad con la S05 | Parcial | Hay seis ítems con rareza y propiedad `apilable`. `tabla_heroes` tiene `guerrero`, `arquera` y `mago`. El catálogo utiliza IDs como `HEROE_GUERRERO` e incorpora además a Sanadora y Coloso. La búsqueda de estadísticas compara IDs literalmente. |
| 4. Caja de botín | Presente en el asset local | `CAJA_BASICA` es apilable y `COMPRA_CAJA_BASICA` entrega una caja por 100 ORO. `MainFlow` tiene el botón conectado. Falta confirmar la publicación actual. |
| 5. Saldos | Parcial | El cliente llama a `LoadAsync` para `saldos` e `inventario`. Inicializa el saldo del jugador nuevo desde el catálogo. No conserva el lock devuelto al crear el saldo antes de la primera compra, y puede guardar un saldo vacío si falta el catálogo. No se encontró una vista que muestre los valores de ORO y GEMAS. |
| 6. Inventario | Parcial | El cliente crea listas vacías cuando falta la llave y añade héroes u objetos en sus listas respectivas. El estado se registra en consola. Faltan el listado en pantalla y los eventos de actualización que pide la guía. |
| 7. Compra | Parcial | La escena conecta Guerrero y Caja básica. El precio se lee del catálogo y el cliente envía ambas llaves en un solo `SaveAsync`. Modifica el estado en memoria antes de guardar, aunque la guía pide usar copias. El conflicto se captura y recarga el estado. La cantidad entregada está fija en un ítem por operación. |
| 8. Fondos insuficientes | Parcial | El servicio registra un mensaje y devuelve `false` antes de guardar. La escena no expone la compra del Mago. Falta evidencia de una prueba actual que relea el saldo y el inventario después del rechazo. La validación de fondos se ejecuta en el cliente. La protección prevista en Lab 7 es validar la compra en Cloud Code y restringir la escritura directa del cliente. |
| 9. Comparación cliente y Dashboard | Evidencia histórica parcial | La p. 19 muestra una compra exitosa de Guerrero en la consola. La p. 20 muestra las llaves `inventario` y `saldos` en Cloud Save, y el detalle del saldo de 0 ORO y 10 GEMAS. La interfaz de la captura no muestra ambos estados completos para compararlos. Hoy el Dashboard redirigió a Unity ID y pidió iniciar sesión. |
| 10. Entregables de la guía | Fuera de esta revisión | Canvas solicita el proyecto, las capturas comparadas y la respuesta escrita del paso 8. Este informe documenta el estado observado. |

## Capturas guardadas

Las seis imágenes provienen del PDF adjunto. La p. 4 corresponde al proyecto de verificación del curso. Las pp. 17, 19 y 20 muestran evidencia incluida en el documento: Unity, la compra de Guerrero y Cloud Save. Falta la captura actual del proyecto en el Dashboard.

## Archivos revisados

- `Assets/Editor/RemoteConfig/Data/RemoteConfigDataStoreAsset.asset`
- `Assets/Scripts/Services/UGSRemoteConfigService.cs`
- `Assets/Scripts/Services/UGSEconomiaService.cs`
- `Assets/Scripts/Core/GameBootstrap.cs`
- `Assets/Scenes/MainFlow.unity`
