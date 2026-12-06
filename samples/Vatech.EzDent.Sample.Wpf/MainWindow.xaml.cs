using System;
using System.Windows;
using System.Windows.Controls;
using Vatech.EzDent.Sdk.Models;
using Vatech.EzDent.Sdk.Services;

namespace Vatech.EzDent.Sample.Wpf;

public partial class MainWindow : Window
{
    private readonly IEzDentClient _ezDentClient = new EzDentClient();
    private EzDentExportWatcher? _exportWatcher;

    public MainWindow()
    {
        InitializeComponent();
        BirthdayPicker.SelectedDate = new DateTime(1992, 5, 14);
        LoadInstallationInfo();
    }

    protected override void OnClosed(EventArgs e)
    {
        _exportWatcher?.Dispose();
        _ezDentClient.DeleteLinkageXml();
        base.OnClosed(e);
    }

    private void LoadInstallationInfo()
    {
        var install = _ezDentClient.DiscoverInstallation();
        InstallInfoText.Text = install.IsInstalled
            ? $"Detected EzDent-i v{install.Version?.ToString() ?? "unknown"} at {install.RootDirectory}\n" +
              $"Loader: {install.PreferredLoaderPath}\n" +
              $"Export Path: {install.ExportDirectory ?? "(not configured)"}"
            : "EzDent-i was not auto-detected on this PC. You can still preview generated linkage.xml or set CustomBinDirectory.";

        if (!string.IsNullOrWhiteSpace(install.ExportDirectory))
        {
            try
            {
                _exportWatcher = new EzDentExportWatcher(new EzDentExportWatcherOptions
                {
                    ExportDirectory = install.ExportDirectory,
                    PatientMatcher = new EzDentExportMatcher(_ezDentClient)
                });
                _exportWatcher.ImageExported += (_, args) =>
                {
                    Dispatcher.Invoke(() =>
                    {
                        var matchInfo = args.PatientMatch != null
                            ? $" | Match: {args.PatientMatch.ChartNumber ?? "(none)"} [{args.PatientMatch.Confidence}/{args.PatientMatch.Source}]"
                            : string.Empty;
                        LogBox.AppendText($"[Export] Ready: {args.FilePath} ({args.FileSizeBytes} bytes){matchInfo}\n");
                    });
                };
                _exportWatcher.Start();
            }
            catch (Exception ex)
            {
                LogBox.AppendText($"[Watcher Warning] {ex.Message}\n");
            }
        }
    }

    private async void OpenInEzDentClick(object sender, RoutedEventArgs e)
    {
        var genderName = (GenderBox.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Unknown";
        Enum.TryParse<EzDentGender>(genderName, ignoreCase: true, out var gender);

        var patient = new EzDentPatient
        {
            ChartNumber = ChartNumberBox.Text.Trim(),
            FirstName = FirstNameBox.Text.Trim(),
            LastName = LastNameBox.Text.Trim(),
            Birthday = BirthdayPicker.SelectedDate,
            Gender = gender,
            Mobile = MobileBox.Text.Trim()
        };

        var result = await _ezDentClient.OpenPatientAsync(patient, new EzDentLaunchOptions
        {
            RunAsAdministrator = RunAsAdminCheck.IsChecked == true,
            CleanupLinkageXmlAfterLaunch = true
        });

        if (result.Success)
        {
            LogBox.AppendText($"[OK] Launched {result.LoaderPath} (PID: {result.ProcessId})\n{result.GeneratedXml}\n");
        }
        else
        {
            LogBox.AppendText($"[ERROR:{result.ErrorCode}] {result.ErrorMessage}\n");
        }
    }
}
