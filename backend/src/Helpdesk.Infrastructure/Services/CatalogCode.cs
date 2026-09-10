using System.Globalization;
using System.Text;

namespace Helpdesk.Infrastructure.Services;

/// <summary>
/// Deriva el código corto de un catálogo a partir de su nombre: «Laptop» → LAP, «Disco externo» →
/// DIE. Antes había que inventarlo a mano y el código termina impreso en cada etiqueta de equipo,
/// así que dos personas escribiendo a destiempo podían dejar el catálogo inconsistente.
/// </summary>
public static class CatalogCode
{
    /// <summary>Longitud del código derivado. Cabe en la etiqueta y sigue siendo legible.</summary>
    private const int Length = 3;

    /// <summary>
    /// Devuelve un código libre para <paramref name="name"/>. Si el derivado ya está tomado se
    /// prueban variantes con más letras del nombre y, agotadas, se numera: LAP, LAPT, LAP2…
    /// </summary>
    public static string From(string name, IEnumerable<string> taken)
    {
        var ocupados = taken.Select(c => c.ToUpperInvariant()).ToHashSet();
        var letras = OnlyLetters(name);
        if (letras.Length == 0) letras = "GEN";

        foreach (var candidato in Candidates(name, letras))
            if (!ocupados.Contains(candidato)) return candidato;

        var raiz = Take(letras, Length);
        for (var n = 2; n < 1000; n++)
        {
            var numerado = $"{Take(raiz, 5)}{n}";
            if (!ocupados.Contains(numerado)) return numerado;
        }

        throw new InvalidOperationException($"No se encontró un código libre para «{name}».");
    }

    private static IEnumerable<string> Candidates(string name, string letras)
    {
        // El catálogo existente abrevia la primera palabra —Laptop→LAP, Monitor→MON—, así que ese
        // es el primer intento. Las variantes siguientes sólo entran si el código ya está tomado.
        var palabras = Words(name);
        var primera = palabras.Count > 0 ? palabras[0] : letras;

        yield return Take(primera, Length);

        if (palabras.Count > 1)
        {
            // «Impresora térmica» → IMT, «Disco externo» → DIE: se distingue de la primera palabra sola.
            yield return Take(primera, 2) + Take(palabras[1], 1);
            yield return Take(primera, 1) + Take(palabras[1], 2);
            yield return Take(string.Concat(palabras.Select(p => p[0])), 6);
        }

        for (var largo = Length + 1; largo <= 6 && largo <= primera.Length; largo++)
            yield return Take(primera, largo);

        for (var largo = Length; largo <= 6 && largo <= letras.Length; largo++)
            yield return Take(letras, largo);
    }

    private static List<string> Words(string name) =>
        [.. name.Split([' ', '-', '/', '_'], StringSplitOptions.RemoveEmptyEntries)
            .Select(OnlyLetters)
            .Where(w => w.Length > 0)
            // «de», «del», «y» no aportan a la sigla y la vuelven ilegible.
            .Where(w => w.Length > 2 || Words_Keep.Contains(w))];

    private static readonly HashSet<string> Words_Keep = ["PC", "TV", "UPS", "SSD", "HDD"];

    private static string Take(string value, int count) =>
        value.Length <= count ? value : value[..count];

    /// <summary>Mayúsculas sin tildes ni signos: el código va impreso y debe poder teclearse.</summary>
    private static string OnlyLetters(string value)
    {
        var normalizado = value.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(normalizado.Length);

        foreach (var c in normalizado)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(c)) sb.Append(char.ToUpperInvariant(c));
        }

        return sb.ToString();
    }
}
