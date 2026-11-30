using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Unity.Services.CloudCode.Core;
using Unity.Services.CloudCode.Shared;
using Unity.Services.CloudSave.Model;

namespace Tienda;

public sealed partial class TiendaModule
{
    private const string Progreso = "progreso";
    private const string UltimoCombate = "ultimo_combate";

    [CloudCodeFunction("ResolverCombate")]
    public async Task<ResultadoCombate> ResolverCombate(IExecutionContext context, List<string> equipo, string idRival)
    {
        if (equipo == null || equipo.Count is < 1 or > 3 || equipo.Any(string.IsNullOrWhiteSpace))
            return ResultadoCombate.Rechazo("Selecciona entre uno y tres héroes.");

        var estado = await LeerDatosCombate(context, Inventario, Saldos, Progreso, UltimoCombate);
        if (!estado.TryGetValue(Inventario, out var inventario) ||
            !estado.TryGetValue(Saldos, out var saldosItem) || string.IsNullOrEmpty(saldosItem.WriteLock))
            return ResultadoCombate.Rechazo("Primero inicializa la economía protegida.");

        var heroes = Convertir<InventarioJugador>(inventario.Value).heroes;
        if (equipo.GroupBy(id => id, StringComparer.Ordinal).Any(grupo => heroes.Count(id => id == grupo.Key) < grupo.Count()))
            return ResultadoCombate.Rechazo("El equipo contiene héroes que no posees en esas cantidades.");

        var config = await api.RemoteConfigSettings.AssignSettingsGetAsync(context, context.AccessToken,
            context.ProjectId, context.EnvironmentId, null!, new List<string> { "tabla_heroes", "rivales_npc" });
        var settings = Convertir<JObject>(config.Data.Configs.Settings);
        if (settings["tabla_heroes"] is not JToken tabla || settings["rivales_npc"] is not JToken npc)
            return ResultadoCombate.Rechazo("Falta publicar la configuración de combate.");

        var estadisticas = Convertir<JObject>(tabla)["heroes"]?.ToObject<List<Combatiente>>() ?? new();
        var rivales = Convertir<JObject>(npc)["rivales"]?.ToObject<List<RivalNpc>>() ?? new();
        var rival = rivales.Find(r => r.id == idRival);
        if (rival == null)
            return ResultadoCombate.Rechazo("El rival seleccionado no existe.");

        var propios = new List<Combatiente>();
        foreach (var id in equipo)
        {
            var stats = estadisticas.Find(h => h.id.Equals(id.StartsWith("HEROE_", StringComparison.Ordinal)
                ? id[6..] : id, StringComparison.OrdinalIgnoreCase));
            if (stats == null || !Valido(stats))
                return ResultadoCombate.Rechazo("Faltan estadísticas válidas para uno de los héroes.");
            propios.Add(stats with { id = id });
        }

        if (rival.equipo == null || rival.equipo.Count is < 1 or > 3 || !rival.equipo.All(Valido) ||
            rival.oro < 0 || rival.trofeos < 0)
            return ResultadoCombate.Rechazo("La configuración del rival es inválida.");

        var saldos = Convertir<SaldosJugador>(saldosItem.Value);
        var oro = saldos.monedas.Find(m => m.id == "ORO");
        if (oro == null)
            return ResultadoCombate.Rechazo("La cuenta no tiene un saldo protegido de ORO.");

        int semilla = Random.Shared.Next();
        var simulacion = Simular(propios, rival.equipo, semilla);
        var progreso = estado.TryGetValue(Progreso, out var progresoItem)
            ? Convertir<ProgresoCombate>(progresoItem.Value) : new ProgresoCombate();
        int premio = simulacion.victoria ? (int)Math.Min(rival.oro, int.MaxValue - (long)oro.cantidad) : 0;
        oro.cantidad += premio;
        progreso = simulacion.victoria
            ? progreso with { ganados = progreso.ganados + 1, trofeos = progreso.trofeos + rival.trofeos }
            : progreso with { perdidos = progreso.perdidos + 1, trofeos = Math.Max(0, progreso.trofeos - rival.trofeos / 2) };

        var resultado = new ResultadoCombate(true, simulacion.victoria, false,
            simulacion.victoria ? "Victoria" : "Derrota", idRival, semilla, propios, rival.equipo,
            simulacion.battleLog, premio, oro.cantidad, DateTime.UtcNow.ToString("O"));

        try
        {
            await Guardar(context, new List<SetItemBody>
            {
                new(Saldos, saldos, saldosItem.WriteLock),
                new(Progreso, progreso, progresoItem?.WriteLock!),
                new(UltimoCombate, resultado, estado.GetValueOrDefault(UltimoCombate)?.WriteLock!)
            });
        }
        catch (ApiException ex) when (ex.Response?.StatusCode == HttpStatusCode.Conflict)
        {
            return ResultadoCombate.Rechazo("El estado cambió durante el combate. Inicia un combate nuevo.");
        }
        return resultado;
    }

    [CloudCodeFunction("RepetirCombate")]
    public async Task<ResultadoCombate> RepetirCombate(IExecutionContext context)
    {
        var estado = await LeerDatosCombate(context, UltimoCombate);
        if (!estado.TryGetValue(UltimoCombate, out var item))
            return ResultadoCombate.Rechazo("Todavía no hay un combate para repetir.");
        var previo = Convertir<ResultadoCombate>(item.Value);
        var simulado = Simular(previo.equipoPropio!, previo.equipoRival!, previo.semilla);
        return previo with { repeticion = true, victoria = simulado.victoria, battleLog = simulado.battleLog };
    }

    private async Task<Dictionary<string, Item>> LeerDatosCombate(IExecutionContext context, params string[] llaves)
    {
        var datos = await api.CloudSaveData.GetProtectedItemsAsync(context, context.ServiceToken, context.ProjectId,
            context.PlayerId ?? throw new InvalidOperationException("Falta la identidad del jugador."), llaves.ToList());
        return datos.Data.Results.ToDictionary(item => item.Key);
    }

    private static bool Valido(Combatiente unidad) =>
        !string.IsNullOrWhiteSpace(unidad.id) && unidad.vida is > 0 and <= 10000 &&
        unidad.ataque is >= 0 and <= 10000 && unidad.defensa is >= 0 and <= 10000 && unidad.velocidad >= 0;

    public static Simulacion Simular(IReadOnlyList<Combatiente> propio, IReadOnlyList<Combatiente> rival, int semilla)
    {
        var azar = new Random(semilla);
        var unidades = propio.Select((u, i) => new Unidad(u, true, i))
            .Concat(rival.Select((u, i) => new Unidad(u, false, i)))
            .OrderByDescending(u => u.Stats.velocidad).ToArray();
        var acciones = new List<AccionCombate>();

        for (int turno = 1; turno <= 100; turno++)
        {
            foreach (var unidad in unidades)
            {
                if (unidad.Vida == 0)
                    continue;
                var objetivo = unidades.FirstOrDefault(u => u.Propio != unidad.Propio && u.Vida > 0);
                if (objetivo == null)
                    return new Simulacion(unidad.Propio, acciones);
                int dano = Math.Max(1, unidad.Stats.ataque + azar.Next(-2, 3) - objetivo.Stats.defensa);
                objetivo.Vida = Math.Max(0, objetivo.Vida - dano);
                acciones.Add(new(turno, unidad.Stats.id, objetivo.Stats.id, unidad.Propio,
                    unidad.Indice, objetivo.Indice, dano, objetivo.Vida));
                if (objetivo.Vida == 0 && !unidades.Any(u => u.Propio == objetivo.Propio && u.Vida > 0))
                    return new Simulacion(unidad.Propio, acciones);
            }
        }
        return new Simulacion(false, acciones);
    }

    private sealed class Unidad(Combatiente stats, bool propio, int indice)
    {
        public Combatiente Stats { get; } = stats;
        public bool Propio { get; } = propio;
        public int Indice { get; } = indice;
        public int Vida { get; set; } = stats.vida;
    }
}

public sealed record Combatiente(string id, int vida, int ataque, int defensa, int velocidad);
public sealed record RivalNpc(string id, int oro, int trofeos, List<Combatiente> equipo);
public sealed record ProgresoCombate(int ganados = 0, int perdidos = 0, int trofeos = 0);
public sealed record AccionCombate(int turno, string atacante, string objetivo, bool atacantePropio,
    int indiceAtacante, int indiceObjetivo, int dano, int vidaRestante);
public sealed record Simulacion(bool victoria, List<AccionCombate> battleLog);
public sealed record ResultadoCombate(bool exito, bool victoria, bool repeticion, string mensaje,
    string? idRival = null, int semilla = 0, List<Combatiente>? equipoPropio = null,
    List<Combatiente>? equipoRival = null, List<AccionCombate>? battleLog = null,
    int premio = 0, int saldo = 0, string? fechaUtc = null)
{
    public static ResultadoCombate Rechazo(string mensaje) => new(false, false, false, mensaje);
}
