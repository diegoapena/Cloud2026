using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Unity.Services.CloudCode;

namespace Cloud2026.Services
{
    public static class LiveOpsCliente
    {
        [Serializable] public sealed class Fila
        {
            public string nombre, nivel;
            public int puesto, trofeos;
            public override string ToString() => $"#{puesto} {nombre} · {trofeos} trofeos {nivel}";
        }

        [Serializable] public sealed class Temporada
        {
            public List<Fila> top, vecinos;
            public Fila propia;
            public string cierreUtc, premio;
            public long segundosRestantes;

            public string Formato()
            {
                string lideres = string.Join("\n", (top ?? new List<Fila>()).Select(f => f.ToString()));
                string cercanos = string.Join(" · ", (vecinos ?? new List<Fila>()).Select(f => $"#{f.puesto} {f.nombre}"));
                return $"Top 10\n{lideres}\nTu puesto: {propia?.ToString() ?? "Sin clasificación"}\n" +
                    $"Vecinos: {cercanos}\nCierre UTC: {cierreUtc ?? "Por confirmar"} · Premio: {premio}";
            }
        }

        [Serializable] public sealed class Campana
        {
            public string nombre;
            public decimal descuentoTienda, multiplicadorDano;
        }

        [Serializable] public sealed class Evento
        {
            public Campana campana;
            public bool activo;
            public long segundosRestantes;
        }

        public static Task<Temporada> ConsultarTemporada() => Consultar<Temporada>("VistaTemporada");
        public static Task<Evento> ConsultarEvento() => Consultar<Evento>("VistaEvento");
        public static Task<ProgresionCliente.Nodo> ReclamarBonus() => Consultar<ProgresionCliente.Nodo>("ReclamarBonusBienvenida");

        private static Task<T> Consultar<T>(string endpoint) =>
            CloudCodeService.Instance.CallModuleEndpointAsync<T>("Tienda", endpoint, null);
    }
}
