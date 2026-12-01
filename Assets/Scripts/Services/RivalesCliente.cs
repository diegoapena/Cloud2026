using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Services.CloudCode;
using Unity.Services.CloudSave;
using Unity.Services.CloudSave.Models.Data.Player;

namespace Cloud2026.Services
{
    public static class RivalesCliente
    {
        [Serializable] public sealed class DefensaPublica
        {
            public string nombre, actualizadaUtc, formacion;
            public int nivelCuenta, trofeos;
            public List<string> equipo;
        }

        [Serializable] public sealed class Rival
        {
            public string playerId, nombre;
            public int nivel;
        }

        [Serializable] public sealed class Busqueda
        {
            public bool hubo;
            public string mensaje;
            public int nivel, minimo, maximo, consultas, lecturasConsumidas;
            public List<Rival> candidatos;
        }

        public static Task PublicarDefensaAsync(string nombre, IEnumerable<string> equipo, int nivel)
        {
            var defensa = new DefensaPublica
            {
                nombre = nombre, nivelCuenta = nivel, equipo = new List<string>(equipo),
                formacion = "orden_de_equipo", actualizadaUtc = DateTime.UtcNow.ToString("O")
            };
            return CloudSaveService.Instance.Data.Player.SaveAsync(
                new Dictionary<string, object> { ["defensa"] = defensa, ["nivel"] = nivel },
                new Unity.Services.CloudSave.Models.Data.Player.SaveOptions(new PublicWriteAccessClassOptions()));
        }

        public static async Task<DefensaPublica> LeerDefensaDeAsync(string playerId)
        {
            var datos = await CloudSaveService.Instance.Data.Player.LoadAsync(new HashSet<string> { "defensa" },
                new LoadOptions(new PublicReadAccessClassOptions(playerId)));
            return datos.TryGetValue("defensa", out var item) ? item.Value.GetAs<DefensaPublica>() : null;
        }

        public static Task<Busqueda> BuscarAsync() =>
            CloudCodeService.Instance.CallModuleEndpointAsync<Busqueda>("Tienda", "BuscarRival", null);
    }
}
