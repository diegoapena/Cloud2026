using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Unity.Services.CloudCode.Core;
using Unity.Services.CloudSave.Model;

namespace Tienda;

public sealed partial class TiendaModule
{
    private const string Defensa = "defensa";
    private const string Nivel = "nivel";

    [CloudCodeFunction("BuscarRival")]
    public Task<BusquedaRival> BuscarRival(IExecutionContext context) =>
        MedirAsync("BuscarRival", null, () => ConsultarRivales(context), x => x.hubo);

    private async Task<BusquedaRival> ConsultarRivales(IExecutionContext context)
    {
        string jugador = context.PlayerId ?? throw new InvalidOperationException("Falta el jugador.");
        var propias = await LeerPublico(context, jugador, Defensa, Nivel);
        if (!propias.ContainsKey(Defensa) || !propias.TryGetValue(Nivel, out var llave) ||
            !int.TryParse(llave.Value.ToString(), out var nivel) || nivel is < 1 or > 100)
            return new(false, "Publica una defensa con un nivel entre 1 y 100.", 0, 0, 0, 1, 0, new());

        int consultas = 1;
        int lecturas = 0;
        int minimo = nivel, maximo = nivel;
        var candidatos = new List<RivalEncontrado>();
        for (int margen = 2; margen <= 10; margen += 2)
        {
            minimo = Math.Max(1, nivel - margen);
            maximo = Math.Min(100, nivel + margen);
            var filtros = new List<FieldFilter>
            {
                new(Nivel, minimo, FieldFilter.OpEnum.GE, true),
                new(Nivel, maximo, FieldFilter.OpEnum.LE, true)
            };
            var respuesta = await api.CloudSaveData.QueryPublicPlayerDataAsync(context, context.ServiceToken,
                context.ProjectId, new QueryIndexBody(filtros, new List<string> { Defensa, Nivel }, limit: 25, sampleSize: 25));
            consultas++;
            lecturas += respuesta.Data.Results.Count;
            candidatos = respuesta.Data.Results.Where(r => r.Id.ActualInstance is string id && id != jugador)
                .Select(r =>
                {
                    var defensa = r.Data.FirstOrDefault(i => i.Key == Defensa);
                    var valor = r.Data.FirstOrDefault(i => i.Key == Nivel);
                    return defensa == null || valor == null || !int.TryParse(valor.Value.ToString(), out var n)
                        ? null : new RivalEncontrado((string)r.Id.ActualInstance, NombrePublico(defensa.Value), n);
                })
                .OfType<RivalEncontrado>()
                .OrderBy(r => Math.Abs(r.nivel - nivel)).ThenBy(r => r.playerId, StringComparer.Ordinal).ToList();
            if (candidatos.Count >= 2) break;
        }

        return new(candidatos.Count > 0, candidatos.Count > 0 ? "Rivales encontrados." :
            $"No hay rivales entre los niveles {minimo} y {maximo}.", nivel, minimo, maximo, consultas, lecturas, candidatos);
    }

    private async Task<Dictionary<string, Item>> LeerPublico(IExecutionContext context, string jugador, params string[] keys)
    {
        var respuesta = await api.CloudSaveData.GetPublicItemsAsync(context, context.ServiceToken,
            context.ProjectId, jugador, keys.ToList());
        return respuesta.Data.Results.ToDictionary(i => i.Key);
    }

    private async Task<(RivalNpc? Rival, string? Error)> LeerDefensaRival(IExecutionContext context, string id,
        List<Combatiente> estadisticas, JToken? recompensa)
    {
        if (id == context.PlayerId)
            return (null, "No puedes combatir contra tu propia defensa.");
        var publico = await LeerPublico(context, id, Defensa);
        if (!publico.TryGetValue(Defensa, out var item))
            return (null, "El rival seleccionado no existe o no publicó defensa.");

        DefensaPublica? defensa;
        try { defensa = Convertir<DefensaPublica>(item.Value); }
        catch (Newtonsoft.Json.JsonException) { return (null, "La defensa del rival es inválida."); }
        if (defensa?.equipo == null || defensa.equipo.Count == 0)
            return (null, "El rival tiene la defensa vacía: no se puede atacar.");
        if (defensa.equipo.Count > 3 || defensa.equipo.Any(string.IsNullOrWhiteSpace))
            return (null, "La defensa del rival contiene un equipo inválido.");

        var guardado = await api.CloudSaveData.GetProtectedItemsAsync(context, context.ServiceToken,
            context.ProjectId, id, new List<string> { Inventario });
        var inventario = guardado.Data.Results.FirstOrDefault(i => i.Key == Inventario);
        var heroes = inventario == null ? new List<string>() : Convertir<InventarioJugador>(inventario.Value).heroes;
        if (defensa.equipo.GroupBy(x => x, StringComparer.Ordinal).Any(g => heroes.Count(x => x == g.Key) < g.Count()))
            return (null, "La defensa declara héroes que no posee el rival.");

        var equipo = new List<Combatiente>();
        foreach (var heroe in defensa.equipo)
        {
            var stats = BuscarEstadisticas(estadisticas, heroe);
            if (stats == null || !Valido(stats)) return (null, "Faltan estadísticas válidas del rival.");
            equipo.Add(stats with { id = heroe });
        }
        var premio = recompensa?.ToObject<RecompensaPvp>() ?? new RecompensaPvp(200, 10);
        return (new RivalNpc(id, premio.oro, premio.trofeos, equipo), null);
    }

    private static string NombrePublico(object valor)
    {
        try
        {
            var nombre = Convertir<DefensaPublica>(valor)?.nombre;
            return string.IsNullOrWhiteSpace(nombre) ? "Rival" : nombre[..Math.Min(36, nombre.Length)];
        }
        catch (Newtonsoft.Json.JsonException) { return "Rival"; }
    }

    private static Combatiente? BuscarEstadisticas(List<Combatiente> estadisticas, string id) =>
        estadisticas.Find(h => string.Equals(h.id, id.StartsWith("HEROE_", StringComparison.Ordinal)
            ? id[6..] : id, StringComparison.OrdinalIgnoreCase));
}

public sealed record DefensaPublica(string nombre, int nivelCuenta, int trofeos, List<string> equipo,
    string actualizadaUtc, string formacion = "orden_de_equipo");
public sealed record RecompensaPvp(int oro, int trofeos);
public sealed record RivalEncontrado(string playerId, string nombre, int nivel);
public sealed record BusquedaRival(bool hubo, string mensaje, int nivel, int minimo, int maximo,
    int consultas, int lecturasConsumidas, List<RivalEncontrado> candidatos);
