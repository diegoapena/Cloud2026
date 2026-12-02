using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Unity.Services.CloudCode.Core;
using Unity.Services.CloudCode.Shared;
using Unity.Services.CloudSave.Model;
using Unity.Services.RemoteConfig.Model;

namespace Tienda;

public sealed partial class TiendaModule
{
    private const string Campana = "campana_evento";
    private const string Bienvenida = "bonus_bienvenida";

    [CloudCodeFunction("VistaEvento")]
    public async Task<VistaCampana> VistaEvento(IExecutionContext context)
    {
        var config = await api.RemoteConfigSettings.AssignSettingsGetAsync(context, context.AccessToken,
            context.ProjectId, context.EnvironmentId, null!, new List<string> { Campana });
        var campana = LeerCampana(Convertir<JObject>(config.Data.Configs.Settings)[Campana]);
        var ahora = DateTimeOffset.UtcNow;
        return new(campana, EstaActivo(campana, ahora),
            EstaActivo(campana, ahora) ? (long)Math.Max(0, (campana.finUtc - ahora).TotalSeconds) : 0);
    }

    [CloudCodeFunction("ReclamarBonusBienvenida")]
    public async Task<ResultadoNodo> ReclamarBonusBienvenida(IExecutionContext context)
    {
        var estado = await LeerDatosCombate(context, Perfil, Saldos);
        if (!estado.TryGetValue(Saldos, out var saldo) || string.IsNullOrEmpty(saldo.WriteLock))
            return new(false, "Inicializa tu economía.");
        var perfil = LeerPerfil(estado);
        if (perfil.bonoBienvenida || perfil.nivel > 1)
            return new(false, "El bonus ya fue reclamado o tu nivel supera el permitido.");
        var solicitud = new SettingsDeliveryRequest(projectId: context.ProjectId, environmentId: context.EnvironmentId,
            key: new List<string> { Bienvenida },
            attributes: new RequestAttributes(new UnityAttributes(), new(), new() { ["nuevo"] = "true" }));
        var config = await api.RemoteConfigSettings.AssignSettingsAsync(context, context.AccessToken, solicitud);
        var settings = Convertir<JObject>(config.Data.Configs.Settings);
        var premio = settings[Bienvenida] is JToken json ? Convertir<BonusBienvenida>(json) : null;
        if (premio == null || premio.cantidad <= 0 || premio.cantidad > 10000)
            return new(false, "No hay un bonus de bienvenida activo.");
        var saldos = Convertir<SaldosJugador>(saldo.Value);
        var moneda = saldos.monedas.Find(m => m.id == premio.moneda);
        if (moneda == null) return new(false, "La moneda no existe.");
        moneda.cantidad = (int)Math.Min(int.MaxValue, (long)moneda.cantidad + premio.cantidad);
        try
        {
            await Guardar(context, new List<SetItemBody>
            {
                new(Saldos, saldos, saldo.WriteLock),
                new(Perfil, perfil with { bonoBienvenida = true }, estado.GetValueOrDefault(Perfil)?.WriteLock!)
            });
        }
        catch (ApiException ex) when (ex.Response?.StatusCode == HttpStatusCode.Conflict)
        {
            return new(false, "El estado cambió. Vuelve a consultar el bonus.");
        }
        return new(true, "Bonus acreditado.", moneda.cantidad);
    }

    private static ConfigEvento LeerCampana(JToken? json) => json == null ? new() : Convertir<ConfigEvento>(json);
    public static bool EstaActivo(ConfigEvento cfg, DateTimeOffset ahora) =>
        cfg.activo && cfg.inicioUtc <= ahora && ahora < cfg.finUtc;
    public static int PrecioConDescuento(ConfigEvento cfg, DateTimeOffset ahora, string id, int precio) =>
        EstaActivo(cfg, ahora) && cfg.heroesEspeciales.Contains(id) ?
            (int)Math.Ceiling(precio * (1m - Math.Clamp(cfg.descuentoTienda, 0m, 1m))) : precio;

    public static ReglaBotin BotinConEvento(ReglaBotin basico, ConfigEvento cfg, DateTimeOffset ahora) =>
        EstaActivo(cfg, ahora) ? new() { premios = basico.premios.Concat(cfg.botinExclusivo).ToList() } : basico;
}

public sealed record ConfigEvento
{
    public bool activo { get; init; }
    public string id { get; init; } = "";
    public string nombre { get; init; } = "";
    public DateTimeOffset inicioUtc { get; init; }
    public DateTimeOffset finUtc { get; init; }
    public decimal multiplicadorDano { get; init; } = 1;
    public decimal descuentoTienda { get; init; }
    public List<string> heroesEspeciales { get; init; } = new();
    public List<PremioBotin> botinExclusivo { get; init; } = new();
}
public sealed record VistaCampana(ConfigEvento campana, bool activo, long segundosRestantes);
public sealed record BonusBienvenida(string moneda, int cantidad);
