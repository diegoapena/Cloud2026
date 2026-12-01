using Tienda;

namespace TestProject;

public sealed class ProgresionTests
{
    [TestCase(true, 11, 61)]
    [TestCase(true, 12, 62)]
    [TestCase(false, 10, 25)]
    [TestCase(false, 100, 35)]
    public void AplicaExperienciaConTope(bool victoria, int turnos, int esperado) =>
        Assert.That(ReglasProgresion.ExperienciaDelCombate(new(), victoria, turnos), Is.EqualTo(esperado));

    [TestCase(1, 90, 600, 3, 190, 2)]
    [TestCase(1, 33, 66, 1, 99, 0)]
    [TestCase(1, 30, 70, 2, 0, 1)]
    [TestCase(10, 20, 100, 10, 0, 0)]
    public void AplicaNivelesYSobrante(int n, int xp, int nueva, int nivel, int restante, int subidas) =>
        Assert.That(ReglasProgresion.Aplicar(new(), n, xp, nueva), Is.EqualTo(new NivelAplicado(nivel, restante, subidas)));

    [Test]
    public void BotinEsDeterminista()
    {
        var cfg = new ConfigProgresion();
        for (int semilla = 0; semilla < 100; semilla++)
            Assert.That(ReglasProgresion.TirarBotin(cfg.botin, semilla), Is.EqualTo(ReglasProgresion.TirarBotin(cfg.botin, semilla)));
    }

    [Test]
    public void DistribucionDeCuatroMilSemillas()
    {
        var cfg = new ConfigProgresion();
        var grupos = Enumerable.Range(0, 4000).Select(i => ReglasProgresion.TirarBotin(cfg.botin, i)?.id ?? "NADA")
            .GroupBy(id => id).ToDictionary(g => g.Key, g => g.Count());
        TestContext.Out.WriteLine($"4000 semillas: sin botín {grupos["NADA"]}, poción {grupos["POCION"]}, oro {grupos["ORO"]}");
        Assert.That(grupos["NADA"], Is.InRange(1450, 1750));
        Assert.That(grupos["POCION"], Is.InRange(1450, 1750));
        Assert.That(grupos["ORO"], Is.InRange(650, 950));
    }

    [Test]
    public void RechazaPrerequisitoFaltante()
    {
        var nodo = new ConfigProgresion().nodos[1];
        Assert.That(ReglasProgresion.ValidarNodo(nodo, new(2, 0, new()), 500), Does.Contain("TALENTO_ATAQUE_1"));
    }

    [Test]
    public void RechazaNodoYaComprado()
    {
        var nodo = new ConfigProgresion().nodos[0];
        Assert.That(ReglasProgresion.ValidarNodo(nodo, new(1, 0, new() { nodo.id }), 500), Does.Contain("ya está"));
    }

    [Test]
    public void AceptaNodoConNivelSaldoYPrerequisitos()
    {
        var nodo = new ConfigProgresion().nodos[1];
        Assert.That(ReglasProgresion.ValidarNodo(nodo, new(2, 0, new() { "TALENTO_ATAQUE_1" }), 300), Is.Null);
    }
}
