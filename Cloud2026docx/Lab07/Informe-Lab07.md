# Laboratorio 7 de Cloud2026

El módulo C# **Tienda** se desplegó en el entorno **production** del proyecto **Cloud2026 (1)**. La compra de Guerrero se ejecutó en Cloud Code y Cloud Save registró el débito y la entrega en la clase **Protected**.

| Paso | Resultado | Evidencia |
|---|---|---|
| 1. CLI y proyecto | La CLI 2.0.0 reconoció la cuenta de servicio y verificó `production` en el proyecto vinculado al Editor. Se usó el SDK .NET 10 instalado para compilar el destino `net9.0`. | [Salida de la CLI](01-cli.png) |
| 2. Módulo desplegado | El Dashboard confirmó `ComprarHeroe`, `HoraDelServidor` e `InicializarEconomia`. Unity recibió la hora UTC, el entorno y su ID de jugador. | [Captura del Dashboard](02-tienda-endpoints.jpg) |
| 3. Contrato de compra | La función expone `idCompra` e `idOperacion`. El cliente enlaza esos mismos nombres. | [Extracto del contrato](03-contrato.png) |
| 4. Jugador y catálogo | El servidor obtiene al jugador de `context.PlayerId` y consulta `catalogo_economia` con `context.AccessToken`. El Dashboard mostró la llave publicada en `production`. | [Captura de Remote Config](04-catalogo-production.jpg) |
| 5. Fondos y estado protegido | El servidor lee `Protected` con su token de servicio. Unity recibió el rechazo de Mago por 1200 ORO faltantes. Cloud Save conservó los tres valores y sus write locks. | [Extracto de validación](05-fondos.png), [captura de Unity](05-unity-fondos-insuficientes.png) y [consola](07-consola-unity.png) |
| 6. Escritura en lote | Una llamada guarda `saldos`, `inventario` y `operaciones` con sus write locks. El código devuelve un resultado reintentable ante un 409. | [Extracto de la transacción](06-transaccion.png) |
| 7. Compra desde Unity | La lectura administrativa de Cloud Save confirmó el cambio del jugador de prueba. Pasó de 500 a 0 ORO, mantuvo 10 GEMAS y recibió un Guerrero. | [Captura de Unity](07-unity-despues.png), [comparación de Cloud Save](07-cloud-save-comparacion.png), [antes](07-protected-antes.json) y [después](07-protected-despues.json) |
| 8. Frontera de confianza | La revisión defensiva confirma que el precio, el saldo y la identidad se obtienen en el servidor. La escritura de saldos e inventario usa la clase Protected. | [Extracto de los controles](08-limite-confianza.png) |
| 9. Idempotencia | Se conserva el GUID durante los reintentos. Las últimas 20 compras se guardan junto al cambio económico. El mismo GUID devolvió repetida=true y saldo 0. Tras el reintento y el rechazo, las tres llaves y los write locks coincidieron con la lectura posterior a la compra. | [Consola de Unity](07-consola-unity.png) y [Protected tras reintento](09-protected-tras-reintento.json) |
| 10. Paquete | El ZIP reúne el cliente, el módulo Tienda y la evidencia. Usa el nombre Cloud2026_Lab07 porque el nombre del estudiante no se indicó para el archivo. | `Cloud2026_Lab07.zip` |

## Alcance de la verificación

- El módulo crea el estado protegido nuevo desde el catálogo. Se conservan las llaves Default de Lab 6 fuera del flujo de compra. Importarlas directamente daría autoridad a datos que antes podía escribir el cliente. Una migración de cuentas existentes requeriría una fuente histórica validada.
- Cloud Save aplica write locks después de crear las llaves. La primera inicialización relee antes de escribir, pero la API no ofrece una creación condicional documentada. Queda pendiente garantizar la creación inicial concurrente entre instancias del módulo.
- El control de compra se revisó de forma defensiva. No se realizaron intentos de modificar saldo, precio o identidad para el paso 8.
- La captura web se interrumpió antes de abrir los datos Protected del jugador. Los JSON del antes y el después provienen de la CLI autenticada contra el mismo entorno.

## Conclusión

Cloud Code valida y registra la compra. Unity muestra los valores leídos de Cloud Save Protected después de la operación. El registro de idempotencia usa la misma escritura que el cobro y la entrega.

## Referencias

- Guía de laboratorio 7 adjunta, procedimiento y rúbrica.
- [Unity Cloud Save desde Cloud Code](https://docs.unity.com/en-us/cloud-save/tutorials/cloud-code)
- [Write locks de Cloud Save](https://docs.unity.com/en-us/cloud-save/concepts/write-locks)
