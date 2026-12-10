namespace CroquizadorWpf;

public static class AppVersion
{
    public const string Current = "1.8.36";
    public static string WindowTitle => (TestMode.Active ? "MODO PRUEBA · " : "") + "Croquizador de Ejes y Piñones " + Current;
    public static string Creator => "Creado por Kolopenco · V" + Current;
    public static string CatalogTitle => "Catálogo local · V" + Current;
    public static string SprocketEditorTitle => "Editor de piñón · V" + Current;
}
