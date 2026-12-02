using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using TMPro;
using Unity.Services.Authentication;
using Unity.Services.CloudCode;
using Unity.Services.CloudSave;
using Unity.Services.CloudSave.Models.Data.Player;
using UnityEngine;

namespace Cloud2026.Services
{
    [Serializable] public class MonedaSaldo { public string id; public int cantidad; }
    [Serializable] public class SaldosJugador { public int version = 1; public List<MonedaSaldo> monedas = new(); }
    [Serializable] public class InventarioJugador { public int version = 1; public List<string> objetos = new(); public List<string> heroes = new(); public List<ProgresionCliente.NivelHeroe> nivelesHeroes; }

    public sealed class UGSEconomiaService : MonoBehaviour
    {
        private const string Modulo = "Tienda";
        [SerializeField] private TMP_Text textoEconomia;
        private bool ocupado;
        private readonly Dictionary<string, (string Compra, string Operacion)> pendientes = new();
        private string estado;

        [Serializable]
        private class ResultadoCompra
        {
            public bool Exito { get; set; }
            public bool Repetida { get; set; }
            public bool Reintentar { get; set; }
            public string Mensaje { get; set; }
            public int Saldo { get; set; }
            public int Precio { get; set; }
            public string Moneda { get; set; }
            public string Item { get; set; }
        }

        [Serializable]
        private class HoraServidor
        {
            public string HoraUtc { get; set; }
            public string EnvironmentId { get; set; }
            public string PlayerId { get; set; }
        }

        private void Start()
        {
            if (textoEconomia != null)
                gameObject.AddComponent<ReproductorCombate>().Configurar(textoEconomia, this);
        }

        public async Task CargarEconomia()
        {
            if (ocupado || !AuthenticationService.Instance.IsSignedIn)
                return;

            ocupado = true;
            var jugador = AuthenticationService.Instance.PlayerId;
            estado = null;
            Mostrar("Cargando economía protegida…");
            try
            {
                Telemetria.SesionIniciada();
                var hora = await CloudCodeService.Instance.CallModuleEndpointAsync<HoraServidor>(
                    Modulo, "HoraDelServidor", null);
                Debug.Log($"[Lab 7] Hora del servidor: {hora.HoraUtc} | Entorno: {hora.EnvironmentId} | Jugador: {hora.PlayerId}");
                if (!SesionActual(jugador))
                    return;

                if (!await CloudCodeService.Instance.CallModuleEndpointAsync<bool>(Modulo, "InicializarEconomia", null))
                {
                    Mostrar("La economía protegida no está disponible. Revisa el catálogo.");
                    return;
                }
                await RefrescarAsync(jugador, "Economía protegida sincronizada.");
            }
            catch (Exception ex)
            {
                if (SesionActual(jugador))
                    Mostrar("No se pudo cargar la economía de Tienda.");
                Debug.LogWarning($"[Lab 7] Carga: {ex.Message}");
            }
            finally
            {
                ocupado = false;
            }
        }

        public void ComprarGuerrero() => DesdeTienda("COMPRA_GUERRERO");
        public void ComprarCajaBasica() => DesdeTienda("COMPRA_CAJA_BASICA");
        public void ComprarMago() => DesdeTienda("COMPRA_MAGO");

        private void DesdeTienda(string compra)
        {
            Telemetria.Registrar("tienda_abierta");
            _ = RealizarCompra(compra);
        }

        public async Task<bool> RealizarCompra(string idCompra)
        {
            if (ocupado)
                return false;
            if (!AuthenticationService.Instance.IsSignedIn)
            {
                Mostrar("Inicia sesión para comprar.");
                return false;
            }

            var jugador = AuthenticationService.Instance.PlayerId;
            if (!pendientes.TryGetValue(jugador, out var pendiente))
            {
                pendiente = (idCompra, Guid.NewGuid().ToString("D"));
                pendientes.Add(jugador, pendiente);
            }
            if (pendiente.Compra != idCompra)
            {
                Mostrar($"Reintenta primero la operación pendiente {pendiente.Compra}.");
                return false;
            }

            ocupado = true;
            Mostrar("Procesando compra en el servidor…");
            try
            {
                var args = new Dictionary<string, object>
                {
                    ["idCompra"] = idCompra,
                    ["idOperacion"] = pendiente.Operacion
                };

                ResultadoCompra resultado = null;
                for (int intento = 0; intento < 3; intento++)
                {
                    if (!SesionActual(jugador))
                        return false;
                    resultado = await CloudCodeService.Instance.CallModuleEndpointAsync<ResultadoCompra>(
                        Modulo, "ComprarHeroe", args);
                    if (!resultado.Reintentar)
                        break;
                    await Task.Delay(150 * (intento + 1));
                }

                if (!resultado.Reintentar)
                    pendientes.Remove(jugador);
                if (SesionActual(jugador) && !resultado.Repetida && !resultado.Reintentar)
                {
                    if (resultado.Exito && idCompra != "COMPRA_CAJA_BASICA")
                        Telemetria.Registrar("personaje_comprado", ("personaje", resultado.Item ?? ""),
                            ("precio", resultado.Precio), ("moneda", resultado.Moneda ?? ""));
                    else if (resultado.Mensaje?.StartsWith("Te faltan", StringComparison.Ordinal) == true)
                        Telemetria.Registrar("compra_fallida_sin_fondos", ("saldo", resultado.Saldo));
                }
                string mensaje = resultado.Repetida ? "Compra ya confirmada por el servidor." : resultado.Mensaje;
                Debug.Log($"[Lab 7] {idCompra}: {mensaje}");
                try
                {
                    await RefrescarAsync(jugador, mensaje);
                }
                catch (Exception ex)
                {
                    if (SesionActual(jugador))
                    {
                        estado = null;
                        Mostrar($"{mensaje} No se pudo refrescar Cloud Save.");
                    }
                    Debug.LogWarning($"[Lab 7] Refresco: {ex.Message}");
                }
                return resultado.Exito;
            }
            catch (Exception ex)
            {
                if (SesionActual(jugador))
                    Mostrar("Sin confirmación del servidor. Pulsa el mismo botón para reintentar.");
                Debug.LogWarning($"[Lab 7] Compra: {ex.Message}");
                return false;
            }
            finally
            {
                ocupado = false;
            }
        }

        private async Task RefrescarAsync(string jugador, string mensaje)
        {
            if (!SesionActual(jugador))
                return;
            var datos = await CloudSaveService.Instance.Data.Player.LoadAsync(
                new HashSet<string> { "saldos", "inventario" },
                new LoadOptions(new ProtectedReadAccessClassOptions()));
            if (!SesionActual(jugador))
                return;

            var saldos = datos["saldos"].Value.GetAs<SaldosJugador>();
            var inventario = datos["inventario"].Value.GetAs<InventarioJugador>();
            string monedas = string.Join("  ·  ", saldos.monedas.Select(m => $"{m.id} {m.cantidad}"));
            estado = $"Saldos protegidos  {monedas}\nHéroes  {Lista(inventario.heroes)}\nObjetos  {Lista(inventario.objetos)}";
            Mostrar(mensaje);
        }

        public void LimpiarEstado()
        {
            estado = null;
            Mostrar("Inicia sesión para consultar la economía.");
        }

        private void Mostrar(string mensaje)
        {
            if (textoEconomia != null)
                textoEconomia.text = estado == null ? mensaje : $"{estado}\n{mensaje}";
        }

        private static bool SesionActual(string jugador) =>
            AuthenticationService.Instance.IsSignedIn && AuthenticationService.Instance.PlayerId == jugador;

        private static string Lista(List<string> valores) =>
            valores.Count > 0 ? string.Join(", ", valores) : "—";
    }
}
