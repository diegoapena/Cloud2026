using Tienda;

namespace TestProject;

public sealed class CombateTests
{
    private static readonly Combatiente Guerrero = new("HEROE_GUERRERO", 140, 12, 9, 8);
    private static readonly Combatiente Bandido = new("bandido", 80, 12, 4, 6);

    [Test]
    public void MismaSemillaMismoRegistro()
    {
        var a = TiendaModule.Simular(new[] { Guerrero }, new[] { Bandido }, 856593371);
        var b = TiendaModule.Simular(new[] { Guerrero }, new[] { Bandido }, 856593371);
        Assert.That(a.battleLog, Is.EqualTo(b.battleLog));
        TestContext.Out.WriteLine($"Semilla 856593371 · victoria {a.victoria} · {a.battleLog.Count} acciones");
        foreach (var accion in a.battleLog)
            TestContext.Out.WriteLine($"Turno {accion.turno} · {accion.atacante} → {accion.objetivo} · daño {accion.dano} · vida {accion.vidaRestante}");
    }

    [Test]
    public void RespetaOrdenEstablePorVelocidad()
    {
        var a = Guerrero with { id = "a", velocidad = 9 };
        var b = Guerrero with { id = "b", velocidad = 9 };
        var c = Bandido with { id = "c", velocidad = 10 };
        var log = TiendaModule.Simular(new[] { a, b }, new[] { c }, 1).battleLog;
        Assert.That(log.Take(3).Select(x => x.atacante), Is.EqualTo(new[] { "c", "a", "b" }));
    }

    [Test]
    public void DañoNuncaBajaDeUno()
    {
        var defensivo = Guerrero with { ataque = 0, defensa = 100 };
        var r = TiendaModule.Simular(new[] { defensivo }, new[] { defensivo }, 1);
        Assert.That(r.battleLog.All(x => x.dano == 1), Is.True);
    }

    [Test]
    public void CombateTerminaAlCaerElUltimoRival()
    {
        var r = TiendaModule.Simular(new[] { Guerrero }, new[] { Bandido with { vida = 1 } }, 1);
        Assert.That(r.victoria, Is.True);
        Assert.That(r.battleLog, Has.Count.EqualTo(1));
        Assert.That(r.battleLog[0].vidaRestante, Is.Zero);
    }

    [Test]
    public void LimitaElCombateACienTurnos()
    {
        var defensivo = Guerrero with { vida = 1000, ataque = 0, defensa = 100 };
        var r = TiendaModule.Simular(new[] { defensivo }, new[] { defensivo }, 1);
        Assert.That(r.victoria, Is.False);
        Assert.That(r.battleLog, Has.Count.EqualTo(200));
        Assert.That(r.battleLog[^1].turno, Is.EqualTo(100));
    }

    [Test]
    public void ConservaLaVidaInicialDeLosEquipos()
    {
        var propios = new List<Combatiente> { Guerrero };
        var rivales = new List<Combatiente> { Bandido };
        TiendaModule.Simular(propios, rivales, 50);
        Assert.That(propios[0].vida, Is.EqualTo(140));
        Assert.That(rivales[0].vida, Is.EqualTo(80));
    }
}
