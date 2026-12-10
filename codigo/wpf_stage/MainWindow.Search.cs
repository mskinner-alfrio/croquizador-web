using System.Windows;
using System.Windows.Input;

namespace CroquizadorWpf;

// Buscador del catálogo: la X borra lo escrito y un clic en cualquier parte de la caja pone el cursor.
public partial class MainWindow
{
    void CatalogSearchClear_Click(object sender,RoutedEventArgs e){CatalogSearchBox.Clear();CatalogSearchBox.Focus();}

    void CatalogSearchFrame_MouseDown(object sender,MouseButtonEventArgs e)
    {
        if(CatalogSearchBox.IsKeyboardFocused)return;
        CatalogSearchBox.Focus();CatalogSearchBox.CaretIndex=CatalogSearchBox.Text.Length;
    }
}
