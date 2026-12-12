namespace JiuguiPet;

internal static class Program
{
    private const string SingleInstanceMutexName = @"Local\JiuguiPet_SingleInstance_Mutex_v1";

    [STAThread]
    private static void Main(string[] args)
    {
        L10n.InitFromArgs(args);

        using var mutex = new Mutex(true, SingleInstanceMutexName, out bool createdNew);
        if (!createdNew)
        {
            MessageBox.Show(
                L10n.T("酒诡桌宠已经在后台运行了，看看任务栏或系统托盘哦！", "Femme Soule Pet is already running! Check your taskbar or system tray."),
                L10n.T("酒诡桌宠", "Femme Soule Pet"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new PetController());
    }
}
