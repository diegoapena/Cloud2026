using System.Diagnostics;
using Tienda;

namespace TestProject;

public sealed class LiveOpsTests
{
    private static readonly Combatiente Heroe = new("heroe", 140, 22, 9, 8);
    private static readonly Combatiente Rival = new("rival", 80, 12, 4, 6);
    private static readonly DateTimeOffset Inicio = new(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);

    [TestCase(2, false, 10, 0)]
    [TestCase(100, false, 10, 95)]
    [TestCase(100, true, 10, 110)]
    [TestCase(int.MaxValue, true, 20, int.MaxValue)]
    public void TrofeosQuedanDentroDeRango(int anterior, bool victoria, int recompensa, int total) =>
        Assert.That(TiendaModule.CambioDeTrofeos(anterior, victoria, recompensa), Is.EqualTo(total));

    [Test]
    public void CampanaSoloAfectaProductosElegiblesEnSuVentana()
    {
        var cfg = new ConfigEvento
        {
            activo = true,
            inicioUtc = Inicio,
            finUtc = Inicio.AddHours(24),
            descuentoTienda = .25m,
            heroesEspeciales = new() { "HEROE_MAGO" }
        };
        Assert.Multiple(() =>
        {
            Assert.That(TiendaModule.PrecioConDescuento(cfg, Inicio.AddSeconds(-1), "HEROE_MAGO", 101), Is.EqualTo(101));
            Assert.That(TiendaModule.PrecioConDescuento(cfg, Inicio, "HEROE_MAGO", 101), Is.EqualTo(76));
            Assert.That(TiendaModule.PrecioConDescuento(cfg, Inicio, "HEROE_GUERRERO", 101), Is.EqualTo(101));
            Assert.That(TiendaModule.PrecioConDescuento(cfg, cfg.finUtc, "HEROE_MAGO", 101), Is.EqualTo(101));
        });
    }

    [Test]
    public void EquipoVacioPierdeSinAcciones()
    {
        var resultado = TiendaModule.Simular(Array.Empty<Combatiente>(), new[] { Rival }, 30);
        Assert.Multiple(() =>
        {
            Assert.That(resultado.victoria, Is.False);
            Assert.That(resultado.battleLog, Is.Empty);
        });
    }

    [Test]
    public async Task CincuentaSimulacionesLocalesConcurrentes()
    {
        var salida = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var llamadas = Enumerable.Range(1, 50).Select(async semilla =>
        {
            await salida.Task;
            long marca = Stopwatch.GetTimestamp();
            var resultado = TiendaModule.Simular(new[] { Heroe }, new[] { Rival }, semilla);
            return (Duracion: Stopwatch.GetElapsedTime(marca).TotalMilliseconds, Acciones: resultado.battleLog.Count);
        }).ToArray();
        var total = Stopwatch.StartNew();
        salida.SetResult();
        var resultados = await Task.WhenAll(llamadas);
        total.Stop();
        Assert.That(resultados, Has.Length.EqualTo(50));
        Assert.That(resultados.All(r => r.Acciones > 0), Is.True);
        TestContext.Out.WriteLine($"50 simulaciones locales · errores 0 · total {total.Elapsed.TotalMilliseconds:F3} ms · media {resultados.Average(r => r.Duracion):F3} ms · máximo {resultados.Max(r => r.Duracion):F3} ms");
    }
}

