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
    private const string Perfil = "perfil";
    private const string ProgresionConfig = "progresion";
    private const string RegistroCombate = "combate";
    private const string MensajeRepetido = "Este combate ya se había resuelto: mismo resultado, sin volver a premiar.";

    [CloudCodeFunction("DesbloquearNodo")]
    public async Task<ResultadoNodo> DesbloquearNodo(IExecutionContext context, string idNodo)
    {
        if (!IdValido(idNodo)) return new(false, "Identificador de nodo inválido.");
        var cfg = await api.RemoteConfigSettings.AssignSettingsGetAsync(context, context.AccessToken,
            context.ProjectId, context.EnvironmentId, null!, new List<string> { ProgresionConfig });
        var reglas = ConfigurarProgresion(Convertir<JObject>(cfg.Data.Configs.Settings)[ProgresionConfig]);
        var estado = await LeerDatosCombate(context, Perfil, Saldos);
        if (!estado.TryGetValue(Saldos, out var saldoItem) || string.IsNullOrEmpty(saldoItem.WriteLock))
            return new(false, "Primero inicializa la economía protegida.");
        var perfil = LeerPerfil(estado);
        var saldos = Convertir<SaldosJugador>(saldoItem.Value);
        var oro = saldos.monedas.Find(m => m.id == "ORO");
        var nodo = reglas.nodos.Find(n => n.id == idNodo);
        string? rechazo = ReglasProgresion.ValidarNodo(nodo, perfil, oro?.cantidad ?? 0);
        if (rechazo != null || oro == null)
            return new(false, rechazo ?? "Falta el saldo protegido de ORO.");

        oro.cantidad -= nodo!.costo;
        perfil.nodos.Add(idNodo);
        try
        {
            await Guardar(context, new List<SetItemBody>
            {
                new(Saldos, saldos, saldoItem.WriteLock),
                new(Perfil, perfil, estado.GetValueOrDefault(Perfil)?.WriteLock!)
            });
        }
        catch (ApiException ex) when (ex.Response?.StatusCode == HttpStatusCode.Conflict)
        {
            return new(false, "El estado cambió. Vuelve a consultar el nodo.");
        }
        return new(true, "Nodo desbloqueado.", oro.cantidad);
    }

    private static PerfilProgresion LeerPerfil(Dictionary<string, Item> estado) =>
        estado.TryGetValue(Perfil, out var item) ? Convertir<PerfilProgresion>(item.Value) :
            new PerfilProgresion(1, 0, new());

    private static ConfigProgresion ConfigurarProgresion(JToken? json) =>
        json == null ? new ConfigProgresion() : Convertir<ConfigProgresion>(json);

    private static ResultadoCombate? ResultadoAnterior(Dictionary<string, Item> estado, Guid id, List<Operacion> operaciones)
    {
        var operacion = operaciones.Find(o => o.Id == id);
        if (operacion == null) return null;
        if (operacion.IdCompra != RegistroCombate) return ResultadoCombate.Rechazo("El identificador corresponde a otra operación.");
        if (estado.TryGetValue(UltimoCombate, out var item))
        {
            var previo = Convertir<ResultadoCombate>(item.Value);
            if (previo.idOperacion == id.ToString("D"))
                return previo with { repetida = true, mensaje = MensajeRepetido };
        }
        return ResultadoCombate.Rechazo("Este combate anterior ya fue premiado.") with { repetida = true };
    }

    private static void AplicarBotin(PremioBotin? premio, SaldosJugador saldos, InventarioJugador inventario)
    {
        if (premio == null || premio.cantidad <= 0) return;
        if (premio.tipo == "objeto")
            inventario.objetos.AddRange(Enumerable.Repeat(premio.id, Math.Min(premio.cantidad, 100)));
        else if (premio.tipo == "moneda")
        {
            var moneda = saldos.monedas.Find(m => m.id == premio.id);
            if (moneda != null)
                moneda.cantidad += (int)Math.Min(premio.cantidad, int.MaxValue - (long)moneda.cantidad);
        }
    }
}

public sealed class ConfigProgresion
{
    public ReglaExperiencia experiencia { get; init; } = new();
    public ReglaNiveles niveles { get; init; } = new();
    public ReglaBotin botin { get; init; } = new() { premios = new()
    {
        new("SIN_BOTIN", "objeto", 0, 40), new("POCION", "objeto", 1, 40), new("ORO", "moneda", 25, 20)
    }};
    public List<NodoProgresion> nodos { get; init; } = new()
    {
        new("TALENTO_ATAQUE_1", 1, 100, new()),
        new("TALENTO_ATAQUE_2", 2, 300, new() { "TALENTO_ATAQUE_1" }),
        new("TALENTO_DEFENSA_1", 1, 100, new()),
        new("MAESTRIA", 3, 500, new() { "TALENTO_ATAQUE_2", "TALENTO_DEFENSA_1" })
    };
}

public sealed record ReglaExperiencia(int victoria = 50, int derrota = 15, int porTurno = 1, int topeTurnos = 20,
    bool caidosGanan = false);
public sealed record ReglaNiveles(int maximo = 10, int costoBase = 100);
public sealed class ReglaBotin { public List<PremioBotin> premios { get; init; } = new(); }
public sealed record PremioBotin(string id, string tipo, int cantidad, int peso);
public sealed record NodoProgresion(string id, int nivelMinimo, int costo, List<string> requiere);
public sealed record PerfilProgresion(int nivel, int experiencia, List<string> nodos, bool bonoBienvenida = false);
public sealed record NivelHeroe(string id, int nivel = 1, int experiencia = 0);
public sealed record NivelAplicado(int nivel, int experiencia, int subidas);
public sealed record ResultadoNodo(bool exito, string mensaje, int saldo = 0);

public static class ReglasProgresion
{
    public static int ExperienciaDelCombate(ReglaExperiencia cfg, bool victoria, int turnos) =>
        (int)Math.Min(int.MaxValue, Math.Max(0, victoria ? cfg.victoria : cfg.derrota) +
            (long)Math.Max(0, cfg.porTurno) * Math.Clamp(turnos, 0, Math.Max(0, cfg.topeTurnos)));

    public static NivelAplicado Aplicar(ReglaNiveles cfg, int nivel, int experiencia, int ganada)
    {
        int maximo = Math.Clamp(cfg.maximo, 1, 100);
        int inicial = Math.Max(1, nivel);
        nivel = inicial;
        long restante = Math.Max(0, experiencia) + (long)Math.Max(0, ganada);
        while (nivel < maximo)
        {
            long costo = (long)Math.Max(1, cfg.costoBase) * nivel * nivel;
            if (restante < costo) break;
            restante -= costo;
            nivel++;
        }
        return new(nivel, nivel >= maximo ? 0 : (int)Math.Min(int.MaxValue, restante), nivel - inicial);
    }

    public static PremioBotin? TirarBotin(ReglaBotin cfg, int semilla)
    {
        long total = cfg.premios.Sum(p => (long)Math.Max(0, p.peso));
        if (total == 0) return null;
        long tirada = new Random(semilla ^ 0x5EED).NextInt64(total);
        foreach (var premio in cfg.premios)
        {
            tirada -= Math.Max(0, premio.peso);
            if (tirada < 0) return premio.cantidad > 0 ? premio : null;
        }
        return null;
    }

    public static string? ValidarNodo(NodoProgresion? nodo, PerfilProgresion perfil, int oro)
    {
        if (nodo == null) return "El nodo no existe.";
        if (perfil.nodos.Contains(nodo.id)) return "El nodo ya está desbloqueado.";
        var faltantes = nodo.requiere.Where(id => !perfil.nodos.Contains(id)).ToList();
        if (faltantes.Count != 0) return "Falta desbloquear antes: " + string.Join(", ", faltantes);
        if (perfil.nivel < nodo.nivelMinimo) return $"Necesitas nivel de cuenta {nodo.nivelMinimo}.";
        if (nodo.costo < 0 || oro < nodo.costo) return "Saldo insuficiente para desbloquear el nodo.";
        return null;
    }
}
