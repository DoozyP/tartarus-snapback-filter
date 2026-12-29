using System;
using System.Threading;
using System.Windows.Forms;

static class Program
{
    [STAThread]
    static int Main()
    {
        using var mutex = new Mutex(true, @"Local\TartarusLeagueFilter_02EB", out var first);
        if (!first)
        {
            MessageBox.Show("The filter is already open.", "Tartarus Filter");
            return 1;
        }
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
        return 0;
    }
}
