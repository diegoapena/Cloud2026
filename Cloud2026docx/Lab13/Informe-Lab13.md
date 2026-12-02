# Lab 13 · Telemetría
El jugador decide desde Temporada y evento. El cliente comprueba el consentimiento de Unity antes de emitir eventos.
| Evento | Parámetros personalizados |
| --- | --- |
| juego_iniciado, tutorial_completado, primer_combate_iniciado, combate_iniciado, tienda_abierta | Sin parámetros |
| combate_ganado, combate_perdido | nivel (int) |
| personaje_comprado | personaje (string), precio (int), moneda (string) |
| compra_fallida_sin_fondos | saldo (int) |
Embudo propuesto por jugadores únicos: juego iniciado → tutorial completado → primer combate → primera victoria → primera compra. Fijar ventana y analizar cada conversión sobre usuarios elegibles del paso anterior.
Los esquemas del Event Manager, la recepción y el embudo necesitan validación en Dashboard. Sin observaciones de usuarios para interpretar.
Documentación: https://docs.unity.com/en-us/analytics/events/record-event

