using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Unity.Services.CloudCode;
using Unity.Services.CloudSave;
using Unity.Services.CloudSave.Models.Data.Player;

namespace Cloud2026.Services
{
    public static class ProgresionCliente
    {
        [Serializable] public sealed class Perfil
        {
            public int nivel = 1;
            public int experiencia;
            public bool bonoBienvenida;
            public List<string> nodos = new();
        }

        [Serializable] public sealed class NivelHeroe
        {
            public string id;
            public int nivel, experiencia;
        }

        [Serializable] public sealed class Botin
        {
            public string id, tipo;
            public int cantidad, peso;
        }

        [Serializable] public sealed class Nodo
        {
            public bool exito;
            public string mensaje;
            public int saldo;
        }

        [Serializable] public sealed class Progreso
        {
            public int ganados, perdidos, trofeos;
        }

        public static async Task<string> RefrescarAsync()
        {
            var datos = await CloudSaveService.Instance.Data.Player.LoadAsync(
                new HashSet<string> { "perfil", "progreso", "inventario" },
                new LoadOptions(new ProtectedReadAccessClassOptions()));
            var perfil = datos.TryGetValue("perfil", out var p) ? p.Value.GetAs<Perfil>() : new Perfil();
            var progreso = datos.TryGetValue("progreso", out var a) ? a.Value.GetAs<Progreso>() : new Progreso();
            var inventario = datos.TryGetValue("inventario", out var i) ? i.Value.GetAs<InventarioJugador>() : null;
            var heroes = inventario?.nivelesHeroes?.Select(h => $"{h.id.Replace("HEROE_", "")} Nv {h.nivel} ({h.experiencia} XP)") ?? Enumerable.Empty<string>();
            string talentos = perfil.nodos?.Count > 0 ? string.Join(", ", perfil.nodos) : "Ninguno";
            return $"Cuenta Nv {perfil.nivel} · {perfil.experiencia} XP · {progreso.trofeos} trofeos\n" +
                $"Héroes: {string.Join(" · ", heroes)}\nTalentos: {talentos}";
        }

        public static Task<Nodo> DesbloquearAsync(string idNodo) =>
            CloudCodeService.Instance.CallModuleEndpointAsync<Nodo>("Tienda", "DesbloquearNodo",
                new Dictionary<string, object> { ["idNodo"] = idNodo });
    }
}
