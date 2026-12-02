using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Unity.Services.CloudCode.Core;
using Unity.Services.CloudCode.Shared;
using Unity.Services.Leaderboards.Model;

namespace Tienda;

public sealed partial class TiendaModule
{
    private const string TablaTrofeos = "trofeos_dvsc";

    public static int CambioDeTrofeos(int actual, bool victoria, int recompensa) =>
        (int)Math.Clamp((long)Math.Max(0, actual) + (victoria ? Math.Max(0, recompensa) : -Math.Max(0, recompensa) / 2), 0, int.MaxValue);

    private async Task<int> PublicarTrofeosAsync(IExecutionContext context, int total)
    {
        try
        {
            // Lee el último total protegido para reducir envíos obsoletos de combates solapados.
            var estado = await LeerDatosCombate(context, Progreso);
            if (estado.TryGetValue(Progreso, out var item))
                total = Convertir<ProgresoCombate>(item.Value).trofeos;
            var respuesta = await api.Leaderboards.AddLeaderboardPlayerScoreAsync(context, context.ServiceToken,
                Guid.Parse(context.ProjectId), TablaTrofeos, context.PlayerId!, new AddLeaderboardScore(total));
            return respuesta.Data.Rank + 1;
        }
        catch (Exception ex) when (ex is ApiException or System.Net.Http.HttpRequestException or TaskCanceledException)
        {
            return 0;
        }
    }

    [CloudCodeFunction("VistaTemporada")]
    public async Task<TemporadaRanking> VistaTemporada(IExecutionContext context)
    {
        var proyecto = Guid.Parse(context.ProjectId);
        var top = await api.Leaderboards.GetLeaderboardScoresAsync(context, context.AccessToken, proyecto, TablaTrofeos,
            includeMetadata: false, offset: 0, limit: 10);
        FilaRanking? propia = null;
        var vecinos = new List<FilaRanking>();
        try
        {
            var puesto = await api.Leaderboards.GetLeaderboardPlayerScoreAsync(context, context.AccessToken,
                proyecto, TablaTrofeos, context.PlayerId!, false);
            var fila = puesto.Data;
            propia = new(fila.PlayerName ?? "Jugador", fila.Rank + 1, (int)fila.Score, fila.Tier ?? "");
            var rango = await api.Leaderboards.GetLeaderboardScoresPlayerRangeAsync(context, context.AccessToken,
                proyecto, TablaTrofeos, context.PlayerId!, false, 5);
            vecinos = rango.Data.Results.Select(MapearFila).ToList();
        }
        catch (ApiException ex) when (ex.Response?.StatusCode == HttpStatusCode.NotFound) { }

        DateTime? cierre = null;
        try
        {
            var v = await api.Leaderboards.GetLeaderboardVersionsAsync(context, context.AccessToken, proyecto, TablaTrofeos, 1);
            if (v.Data.NextReset != default) cierre = v.Data.NextReset.ToUniversalTime();
        }
        catch (ApiException) { }
        catch (Newtonsoft.Json.JsonException) { }
        var remote = await api.RemoteConfigSettings.AssignSettingsGetAsync(context, context.AccessToken,
            context.ProjectId, context.EnvironmentId, null!, new List<string> { "temporada" });
        var settings = Convertir<JObject>(remote.Data.Configs.Settings);
        var premio = propia == null || settings["temporada"] == null ? "" :
            Convertir<JObject>(settings["temporada"]!)[propia.nivel]?.ToString() ?? "";
        return new(top.Data.Results.Select(MapearFila).ToList(), propia, vecinos,
            cierre?.ToString("O"), cierre.HasValue ? (long)Math.Max(0, (cierre.Value - DateTime.UtcNow).TotalSeconds) : 0, premio);
    }

    private static FilaRanking MapearFila(LeaderboardEntry e) =>
        new(e.PlayerName ?? "Jugador", e.Rank + 1, (int)e.Score, e.Tier ?? "");
}

public sealed record FilaRanking(string nombre, int puesto, int trofeos, string nivel);
public sealed record TemporadaRanking(List<FilaRanking> top, FilaRanking? propia, List<FilaRanking> vecinos,
    string? cierreUtc, long segundosRestantes, string premio);
