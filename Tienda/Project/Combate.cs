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
    public Task<ResultadoCombate> ResolverCombate(IExecutionContext context, List<string> equipo, string idRival, string? idOperacion = null) =>
        MedirAsync("ResolverCombate", idOperacion, () => ProcesarCombate(context, equipo, idRival, idOperacion), x => x.exito);

    private async Task<ResultadoCombate> ProcesarCombate(IExecutionContext context, List<string> equipo, string idRival, string? idOperacion)
    {
        Guid operacion = Guid.NewGuid();
        if (idOperacion != null && !Guid.TryParseExact(idOperacion, "D", out operacion))
            return ResultadoCombate.Rechazo("El identificador de operación es inválido.");
        var estado = await LeerDatosCombate(context, Inventario, Saldos, Progreso, Perfil, Operaciones, UltimoCombate);
        if (!TieneEstadoCompleto(estado) || !estado.TryGetValue(Inventario, out var inventario) ||
            !estado.TryGetValue(Saldos, out var saldosItem))
            return ResultadoCombate.Rechazo("Primero inicializa la economía protegida.");

        var operacionesItem = estado[Operaciones];
        var operaciones = Convertir<List<Operacion>>(operacionesItem.Value);
        var anterior = ResultadoAnterior(estado, operacion, operaciones);
        if (anterior != null) return anterior;
        if (!ValidarEquipo(equipo) || !IdValido(idRival))
            return ResultadoCombate.Rechazo("Selecciona entre uno y tres héroes.");

        var inventarioJugador = Convertir<InventarioJugador>(inventario.Value);
        var heroes = inventarioJugador.heroes;
        if (equipo.GroupBy(id => id, StringComparer.Ordinal).Any(grupo => heroes.Count(id => id == grupo.Key) < grupo.Count()))
            return ResultadoCombate.Rechazo("El equipo contiene héroes que no posees en esas cantidades.");

        var config = await api.RemoteConfigSettings.AssignSettingsGetAsync(context, context.AccessToken,
            context.ProjectId, context.EnvironmentId, null!, new List<string> { "tabla_heroes", "rivales_npc", ProgresionConfig, Campana });
        var settings = Convertir<JObject>(config.Data.Configs.Settings);
        if (settings["tabla_heroes"] is not JToken tabla || settings["rivales_npc"] is not JToken npc)
            return ResultadoCombate.Rechazo("Falta publicar la configuración de combate.");

        var estadisticas = Convertir<JObject>(tabla)["heroes"]?.ToObject<List<Combatiente>>() ?? new();
        var tablaRivales = Convertir<JObject>(npc);
        var rivales = tablaRivales["rivales"]?.ToObject<List<RivalNpc>>() ?? new();
        var rival = rivales.Find(r => r.id == idRival);
        if (rival == null)
        {
            if (string.IsNullOrWhiteSpace(idRival) || idRival.Length > 64)
                return ResultadoCombate.Rechazo("El rival seleccionado no existe.");
            var defensaRival = await LeerDefensaRival(context, idRival, estadisticas, tablaRivales["pvp"]);
            if (defensaRival.Rival == null)
                return ResultadoCombate.Rechazo(defensaRival.Error!);
            rival = defensaRival.Rival;
        }

        var ahora = DateTimeOffset.UtcNow;
        var evento = LeerCampana(settings[Campana]);
        decimal multiplicador = EstaActivo(evento, ahora) ? Math.Clamp(evento.multiplicadorDano, 0.1m, 5m) : 1m;
        var propios = new List<Combatiente>();
        foreach (var id in equipo)
        {
            var stats = BuscarEstadisticas(estadisticas, id);
            if (stats == null || !Valido(stats))
                return ResultadoCombate.Rechazo("Faltan estadísticas válidas para uno de los héroes.");
            propios.Add(stats with { id = id, ataque = (int)Math.Min(10000m, Math.Round(stats.ataque * multiplicador, MidpointRounding.AwayFromZero)) });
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
            ? progreso with { ganados = progreso.ganados + 1, trofeos = CambioDeTrofeos(progreso.trofeos, true, rival.trofeos) }
            : progreso with { perdidos = progreso.perdidos + 1, trofeos = CambioDeTrofeos(progreso.trofeos, false, rival.trofeos) };

        var reglas = ConfigurarProgresion(settings[ProgresionConfig]);
        int turnos = simulacion.battleLog.LastOrDefault()?.turno ?? 0;
        int xp = ReglasProgresion.ExperienciaDelCombate(reglas.experiencia, simulacion.victoria, turnos);
        var perfil = LeerPerfil(estado);
        var nivelCuenta = ReglasProgresion.Aplicar(reglas.niveles, perfil.nivel, perfil.experiencia, xp);
        perfil = perfil with { nivel = nivelCuenta.nivel, experiencia = nivelCuenta.experiencia };

        var nivelesHeroes = inventarioJugador.nivelesHeroes ?? new List<NivelHeroe>();
        inventarioJugador = inventarioJugador with { nivelesHeroes = nivelesHeroes };
        var nivelesGanados = new List<NivelHeroe>();
        foreach (var grupo in propios.Select((heroe, i) => (heroe.id, i)).GroupBy(h => h.id))
        {
            if (!reglas.experiencia.caidosGanan && !grupo.Any(h => simulacion.vidaFinalPropio[h.i] > 0))
                continue;
            int indice = nivelesHeroes.FindIndex(h => h.id == grupo.Key);
            var anteriorHeroe = indice < 0 ? new NivelHeroe(grupo.Key) : nivelesHeroes[indice];
            var nivel = ReglasProgresion.Aplicar(reglas.niveles, anteriorHeroe.nivel, anteriorHeroe.experiencia, xp);
            var nuevo = new NivelHeroe(grupo.Key, nivel.nivel, nivel.experiencia);
            if (indice < 0) nivelesHeroes.Add(nuevo);
            else nivelesHeroes[indice] = nuevo;
            if (nivel.subidas > 0) nivelesGanados.Add(nuevo);
        }
        var botin = simulacion.victoria ? ReglasProgresion.TirarBotin(BotinConEvento(reglas.botin, evento, ahora), semilla) : null;
        AplicarBotin(botin, saldos, inventarioJugador);
        RegistrarOperacion(operaciones, new Operacion(operacion, RegistroCombate, null));

        var resultado = new ResultadoCombate(true, simulacion.victoria, false,
            simulacion.victoria ? "Victoria" : "Derrota", idRival, semilla, propios, rival.equipo,
            simulacion.battleLog, premio, oro.cantidad, DateTime.UtcNow.ToString("O"),
            idOperacion: operacion.ToString("D"), experiencia: xp, nivelCuenta: perfil.nivel,
            heroesQueSubieron: nivelesGanados, botin: botin);

        try
        {
            await Guardar(context, new List<SetItemBody>
            {
                new(Saldos, saldos, saldosItem.WriteLock),
                new(Inventario, inventarioJugador, inventario.WriteLock),
                new(Perfil, perfil, estado.GetValueOrDefault(Perfil)?.WriteLock!),
                new(Operaciones, operaciones, operacionesItem.WriteLock),
                new(Progreso, progreso, progresoItem?.WriteLock!),
                new(UltimoCombate, resultado, estado.GetValueOrDefault(UltimoCombate)?.WriteLock!)
            });
        }
        catch (ApiException ex) when (ex.Response?.StatusCode == HttpStatusCode.Conflict)
        {
            var actual = await LeerDatosCombate(context, Operaciones, UltimoCombate);
            var registro = Convertir<List<Operacion>>(actual[Operaciones].Value);
            return ResultadoAnterior(actual, operacion, registro) ??
                ResultadoCombate.Rechazo("El estado cambió. Reintenta con la misma operación.") with { reintentar = true };
        }
        return resultado with { puestoEnRanking = await PublicarTrofeosAsync(context, progreso.trofeos) };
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
        int[] VidaPropia() => unidades.Where(u => u.Propio).OrderBy(u => u.Indice).Select(u => u.Vida).ToArray();

        for (int turno = 1; turno <= 100; turno++)
        {
            foreach (var unidad in unidades)
            {
                if (unidad.Vida == 0)
                    continue;
                var objetivo = unidades.FirstOrDefault(u => u.Propio != unidad.Propio && u.Vida > 0);
                if (objetivo == null)
                    return new Simulacion(unidad.Propio, acciones, VidaPropia());
                int dano = Math.Max(1, unidad.Stats.ataque + azar.Next(-2, 3) - objetivo.Stats.defensa);
                objetivo.Vida = Math.Max(0, objetivo.Vida - dano);
                acciones.Add(new(turno, unidad.Stats.id, objetivo.Stats.id, unidad.Propio,
                    unidad.Indice, objetivo.Indice, dano, objetivo.Vida));
                if (objetivo.Vida == 0 && !unidades.Any(u => u.Propio == objetivo.Propio && u.Vida > 0))
                    return new Simulacion(unidad.Propio, acciones, VidaPropia());
            }
        }
        return new Simulacion(false, acciones, VidaPropia());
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
public sealed record Simulacion(bool victoria, List<AccionCombate> battleLog, int[] vidaFinalPropio);
public sealed record ResultadoCombate(bool exito, bool victoria, bool repeticion, string mensaje,
    string? idRival = null, int semilla = 0, List<Combatiente>? equipoPropio = null,
    List<Combatiente>? equipoRival = null, List<AccionCombate>? battleLog = null,
    int premio = 0, int saldo = 0, string? fechaUtc = null, string? idOperacion = null,
    bool repetida = false, bool reintentar = false, int experiencia = 0, int nivelCuenta = 1,
    List<NivelHeroe>? heroesQueSubieron = null, PremioBotin? botin = null, int puestoEnRanking = 0)
{
    public static ResultadoCombate Rechazo(string mensaje) => new(false, false, false, mensaje);
}
