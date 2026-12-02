using System;
using System.Diagnostics;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace Tienda;

public sealed partial class TiendaModule
{
    private async Task<T> MedirAsync<T>(string operacion, string? id, Func<Task<T>> ejecutar, Func<T, bool> exitosa)
    {
        var reloj = Stopwatch.StartNew();
        string resultado = "error";
        try
        {
            var respuesta = await ejecutar();
            resultado = exitosa(respuesta) ? "ok" : "rechazada";
            return respuesta;
        }
        finally
        {
            logger?.LogInformation("operacion={Operacion} id={IdOperacion} resultado={Resultado} duracionMs={DuracionMs}",
                operacion, Guid.TryParseExact(id, "D", out var guid) ? guid.ToString("D") : "-", resultado, reloj.ElapsedMilliseconds);
        }
    }

    public static bool IdValido(string? id) => id is { Length: > 0 and <= 64 } &&
        System.Linq.Enumerable.All(id, c => char.IsAsciiLetterOrDigit(c) || c == '_' || c == '-');

    public static bool ValidarEquipo(System.Collections.Generic.IReadOnlyList<string>? equipo) =>
        equipo is { Count: >= 1 and <= 3 } && System.Linq.Enumerable.All(equipo, IdValido);
}
