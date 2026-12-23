using System.Windows;

namespace AcomaView.Views;

public static class WindowActivation
{
    /// <summary>
    /// Pouhé Activate() nemusí stačit, pokud Windows "foreground lock" fokus vrátí jinému oknu
    /// stejného procesu (např. hlavnímu oknu, které se zrovna taky snaží dostat do popředí) -
    /// krátké přepnutí Topmost spolehlivě vynutí přesun na vrchol i v tomto případě.
    /// </summary>
    public static void BringToFront(Window window)
    {
        window.Activate();
        window.Topmost = true;
        window.Topmost = false;
        window.Focus();
    }
}
