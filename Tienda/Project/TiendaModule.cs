using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Unity.Services.CloudCode.Apis;
using Unity.Services.CloudCode.Core;
using Unity.Services.CloudCode.Shared;
using Unity.Services.CloudSave.Model;

namespace Tienda;

public sealed partial class TiendaModule(IGameApiClient api, Microsoft.Extensions.Logging.ILogger<TiendaModule>? logger = null)
{
    private const string Saldos = "saldos";
    private const string Inventario = "inventario";
    private const string Operaciones = "operaciones";
    private const string Catalogo = "catalogo_economia";

    [CloudCodeFunction("HoraDelServidor")]
    public object HoraDelServidor(IExecutionContext context) => new
    {
        HoraUtc = DateTime.UtcNow.ToString("O"),
        context.EnvironmentId,
        context.PlayerId
    };

    [CloudCodeFunction("InicializarEconomia")]
    public async Task<bool> InicializarEconomia(IExecutionContext context)
    {
        var items = await LeerEstado(context);
        if (items.Count != 0)
            return TieneEstadoCompleto(items);

        var catalogo = await LeerCatalogo(context);
        var monedas = catalogo["monedas"]?.ToObject<List<MonedaCatalogo>>();
        if (monedas == null || monedas.Count == 0 ||
            monedas.Any(m => string.IsNullOrWhiteSpace(m.id) || m.inicial < 0 || m.inicial > m.tope) ||
            monedas.Select(m => m.id).Distinct(StringComparer.Ordinal).Count() != monedas.Count)
            return false;

        // Evita importar saldos e inventario que el cliente podía modificar en el Lab 6.
        var saldos = new SaldosJugador(monedas.Select(m => new MonedaSaldo(m.id, m.inicial)).ToList());
        items = await LeerEstado(context);
        if (items.Count != 0)
            return TieneEstadoCompleto(items);

        await Guardar(context, new List<SetItemBody>
        {
            new(Saldos, saldos),
            new(Inventario, new InventarioJugador(new(), new())),
            new(Operaciones, new List<Operacion>()),
            new(Perfil, new PerfilProgresion(1, 0, new()))
        });
        return true;
    }

    [CloudCodeFunction("ComprarHeroe")]
    public Task<ResultadoCompra> ComprarHeroe(IExecutionContext context, string idCompra, string idOperacion) =>
        MedirAsync("ComprarHeroe", idOperacion, () => ProcesarCompra(context, idCompra, idOperacion), x => x.Exito);

    private async Task<ResultadoCompra> ProcesarCompra(IExecutionContext context, string idCompra, string idOperacion)
    {
        if (!IdValido(idCompra) || !Guid.TryParseExact(idOperacion, "D", out var operacion))
            return ResultadoCompra.Rechazo("Identificadores de compra u operación inválidos.");

        var items = await LeerEstado(context);
        if (!TieneEstadoCompleto(items))
            return ResultadoCompra.Rechazo("Inicializa la economía protegida antes de comprar.");

        var operaciones = Convertir<List<Operacion>>(items[Operaciones].Value);
        var repetida = BuscarOperacion(operaciones, operacion, idCompra);
        if (repetida != null)
            return repetida;

        var catalogo = await LeerCatalogo(context);
        var compra = catalogo["compras"]?.ToObject<List<CompraCatalogo>>()?
            .Find(c => c.id == idCompra);
        var item = catalogo["items"]?.ToObject<List<ItemCatalogo>>()?
            .Find(i => i.id == compra?.entregaItem);
        if (compra == null || item == null || string.IsNullOrWhiteSpace(compra.cuestaMoneda) ||
            compra.cuestaCantidad <= 0 || compra.entregaCantidad <= 0 || compra.entregaCantidad > 100 ||
            (!item.apilable && compra.entregaCantidad != 1))
            return ResultadoCompra.Rechazo("La compra no está disponible.");

        var evento = LeerCampana(catalogo[Campana]);
        compra = compra with { cuestaCantidad = PrecioConDescuento(evento, DateTimeOffset.UtcNow, item.id, compra.cuestaCantidad) };
        var saldos = Convertir<SaldosJugador>(items[Saldos].Value);
        var inventario = Convertir<InventarioJugador>(items[Inventario].Value);
        var resultado = AplicarCompra(compra, item, saldos, inventario) with
        { Precio = compra.cuestaCantidad, Moneda = compra.cuestaMoneda, Item = item.id };
        if (!resultado.Exito)
            return resultado;

        if (item.id.StartsWith("HEROE_", StringComparison.Ordinal))
        {
            var niveles = inventario.nivelesHeroes ?? new List<NivelHeroe>();
            if (niveles.All(h => h.id != item.id)) niveles.Add(new NivelHeroe(item.id));
            inventario = inventario with { nivelesHeroes = niveles };
        }
        RegistrarOperacion(operaciones, new Operacion(operacion, idCompra, resultado));
        try
        {
            await Guardar(context, new List<SetItemBody>
            {
                new(Saldos, saldos, items[Saldos].WriteLock),
                new(Inventario, inventario, items[Inventario].WriteLock),
                new(Operaciones, operaciones, items[Operaciones].WriteLock)
            });
        }
        catch (ApiException e) when (e.Response?.StatusCode == HttpStatusCode.Conflict)
        {
            return new ResultadoCompra(false, false, true, "Otra operación actualizó la economía. Vuelve a intentar.");
        }
        return resultado;
    }

    public static ResultadoCompra? BuscarOperacion(List<Operacion> operaciones, Guid id, string idCompra)
    {
        var previa = operaciones.Find(o => o.Id == id);
        if (previa == null)
            return null;
        return previa.IdCompra == idCompra && previa.Resultado != null
            ? previa.Resultado with { Repetida = true }
            : ResultadoCompra.Rechazo("La operación pertenece a otra compra.");
    }

    public static void RegistrarOperacion(List<Operacion> operaciones, Operacion nueva)
    {
        operaciones.Add(nueva);
        if (operaciones.Count > 20)
            operaciones.RemoveRange(0, operaciones.Count - 20);
    }

    public static ResultadoCompra AplicarCompra(
        CompraCatalogo compra, ItemCatalogo item, SaldosJugador saldos, InventarioJugador inventario)
    {
        var moneda = saldos.monedas.Find(m => m.id == compra.cuestaMoneda);
        int saldo = moneda?.cantidad ?? 0;
        if (moneda == null || saldo < compra.cuestaCantidad)
            return ResultadoCompra.Rechazo($"Te faltan {compra.cuestaCantidad - saldo} {compra.cuestaMoneda} para {compra.id}. Tienes {saldo} y cuesta {compra.cuestaCantidad}.");

        var destino = item.id.StartsWith("HEROE_", StringComparison.Ordinal) ? inventario.heroes : inventario.objetos;
        if (!item.apilable && destino.Contains(item.id))
            return ResultadoCompra.Rechazo("Ya tienes este ítem.");

        moneda.cantidad -= compra.cuestaCantidad;
        destino.AddRange(Enumerable.Repeat(item.id, compra.entregaCantidad));
        return new ResultadoCompra(true, false, false, "Compra confirmada.", moneda.cantidad, moneda.id, item.id);
    }

    private static bool TieneEstadoCompleto(Dictionary<string, Item> items) =>
        items.ContainsKey(Saldos) && items.ContainsKey(Inventario) && items.ContainsKey(Operaciones) &&
        items.Values.All(item => !string.IsNullOrEmpty(item.WriteLock));

    private async Task<Dictionary<string, Item>> LeerEstado(IExecutionContext context)
    {
        var datos = await api.CloudSaveData.GetProtectedItemsAsync(
            context, context.ServiceToken, context.ProjectId, context.PlayerId ?? throw new InvalidOperationException("Falta la identidad del jugador."),
            new List<string> { Saldos, Inventario, Operaciones });
        return datos.Data.Results.ToDictionary(i => i.Key);
    }

    private async Task<JObject> LeerCatalogo(IExecutionContext context)
    {
        var respuesta = await api.RemoteConfigSettings.AssignSettingsGetAsync(
            context, context.AccessToken, context.ProjectId, context.EnvironmentId,
            null!, new List<string> { Catalogo, Campana });
        var settings = Convertir<JObject>(respuesta.Data.Configs.Settings);
        var valor = settings[Catalogo];
        var catalogo = valor == null ? new JObject() : Convertir<JObject>(valor);
        if (settings[Campana] != null) catalogo[Campana] = settings[Campana]!.DeepClone();
        return catalogo;
    }

    private Task Guardar(IExecutionContext context, List<SetItemBody> datos) =>
        api.CloudSaveData.SetProtectedItemBatchAsync(
            context, context.ServiceToken, context.ProjectId, context.PlayerId ?? throw new InvalidOperationException("Falta la identidad del jugador."), new SetItemBatchBody(datos));

    private static T Convertir<T>(object valor) => valor switch
    {
        string json => JToken.Parse(json).ToObject<T>()!,
        JValue token when token.Type == JTokenType.String => Convertir<T>(token.Value!),
        JToken token => token.ToObject<T>()!,
        _ => JToken.FromObject(valor).ToObject<T>()!
    };
}

public sealed record MonedaCatalogo(string id, int inicial, int tope);
public sealed record CompraCatalogo(string id, string cuestaMoneda, int cuestaCantidad, string entregaItem, int entregaCantidad);
public sealed record ItemCatalogo(string id, bool apilable);
public sealed record SaldosJugador(List<MonedaSaldo> monedas, int version = 1);
public sealed record InventarioJugador(List<string> heroes, List<string> objetos, int version = 1, List<NivelHeroe>? nivelesHeroes = null);
public sealed class MonedaSaldo(string id, int cantidad)
{
    public string id { get; } = id;
    public int cantidad { get; set; } = cantidad;
}

public sealed record Operacion(Guid Id, string IdCompra, ResultadoCompra? Resultado);
public sealed record ResultadoCompra(
    bool Exito, bool Repetida, bool Reintentar, string Mensaje, int Saldo = 0, string Moneda = "", string Item = "", int Precio = 0)
{
    public static ResultadoCompra Rechazo(string mensaje) => new(false, false, false, mensaje);
}

