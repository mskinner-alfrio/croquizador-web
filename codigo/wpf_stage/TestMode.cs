namespace CroquizadorWpf;

// Modo de pruebas: si CROQUIZADOR_DATOS_PRUEBA apunta a una carpeta, la app guarda ahí
// configuración, catálogo, fotos y borradores, y no usa ni toca los datos reales.
public static class TestMode
{
    public const string Variable = "CROQUIZADOR_DATOS_PRUEBA";
    public static readonly string? Root = Resolve();
    public static bool Active => Root is not null;
    static string? Resolve()
    {
        string? value = Environment.GetEnvironmentVariable(Variable);
        if (string.IsNullOrWhiteSpace(value) || !System.IO.Path.IsPathFullyQualified(value)) return null;
        return System.IO.Path.GetFullPath(value);
    }
    public static string ConfigFolder => System.IO.Path.Combine(Root!, "config");
}
