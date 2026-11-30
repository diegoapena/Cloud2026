using Tienda;

namespace TestProject;

public sealed class Tests
{
    [Test]
    public void CompraDebitaYEntregaElHeroe()
    {
        var saldos = new SaldosJugador(new() { new MonedaSaldo("ORO", 500) });
        var inventario = new InventarioJugador(new(), new());

        var resultado = TiendaModule.AplicarCompra(
            new("COMPRA_GUERRERO", "ORO", 500, "HEROE_GUERRERO", 1),
            new("HEROE_GUERRERO", false), saldos, inventario);

        Assert.That(resultado.Exito, Is.True);
        Assert.That(resultado.Saldo, Is.Zero);
        Assert.That(saldos.monedas[0].cantidad, Is.Zero);
        Assert.That(inventario.heroes, Is.EqualTo(new[] { "HEROE_GUERRERO" }));
        Assert.That(inventario.objetos, Is.Empty);
    }

    [Test]
    public void FondosInsuficientesConservanElEstado()
    {
        var saldos = new SaldosJugador(new() { new MonedaSaldo("ORO", 500) });
        var inventario = new InventarioJugador(new(), new());

        var resultado = TiendaModule.AplicarCompra(
            new("COMPRA_MAGO", "ORO", 1200, "HEROE_MAGO", 1),
            new("HEROE_MAGO", false), saldos, inventario);

        Assert.That(resultado.Exito, Is.False);
        Assert.That(resultado.Mensaje, Does.Contain("700 ORO"));
        Assert.That(saldos.monedas[0].cantidad, Is.EqualTo(500));
        Assert.That(inventario.heroes, Is.Empty);
        Assert.That(inventario.objetos, Is.Empty);
    }

    [Test]
    public void ReintentoDevuelveLaRespuestaOriginalYRechazaOtroProducto()
    {
        var id = Guid.NewGuid();
        var original = new ResultadoCompra(true, false, false, "Confirmada", 0, "ORO", "HEROE_GUERRERO");
        var operaciones = new List<Operacion> { new(id, "COMPRA_GUERRERO", original) };

        Assert.That(TiendaModule.BuscarOperacion(operaciones, id, "COMPRA_GUERRERO"),
            Is.EqualTo(original with { Repetida = true }));
        Assert.That(TiendaModule.BuscarOperacion(operaciones, id, "COMPRA_MAGO")?.Exito, Is.False);
        Assert.That(operaciones, Has.Count.EqualTo(1));
    }

    [Test]
    public void ConservaLasUltimasVeinteOperaciones()
    {
        var operaciones = new List<Operacion>();
        for (int i = 0; i < 21; i++)
            TiendaModule.RegistrarOperacion(operaciones, new(Guid.NewGuid(), i.ToString(),
                new ResultadoCompra(true, false, false, "Confirmada")));

        Assert.That(operaciones, Has.Count.EqualTo(20));
        Assert.That(operaciones[0].IdCompra, Is.EqualTo("1"));
        Assert.That(operaciones[^1].IdCompra, Is.EqualTo("20"));
    }
}
