# Lab 16 · Auditoría defensiva
Unity → Authentication → Cloud Code Tienda → Cloud Save Protected / Remote Config / Leaderboards.
El cliente envía la intención de compra y el identificador de operación. Tienda valida, calcula el precio y persiste saldos e inventario con write locks. Los resúmenes públicos de defensa se consultan por la ruta de Cloud Code.
La política Cloud2026RankingSoloServidor deniega escritura de puntuaciones a jugadores en development. El propio módulo publica con el token de servicio tras guardar el resultado. La consulta pública no se ve afectada por la regla de escritura.
| Hallazgo | Estado y verificación |
| --- | --- |
| Escritura de ranking por cliente | Política desplegada en development. Verificación dinámica pendiente. |
| Puntuaciones concurrentes | La publicación vuelve a leer el estado protegido. Una carrera todavía puede reordenar dos escrituras. |
| Estado protegido | Se revisaron accesos y write locks en código. Validación remota de concurrencia pendiente. |
| Privilegios de cuenta | Pendiente inspeccionar roles y verificar fechas de rotación con un administrador. |
| Logs | Métricas uniformes de operación, resultado y duración. Confirmar ingreso en el panel. |
| Telemetría | Consentimiento explícito desde Unity. Registro de esquemas y recepción pendientes. |
