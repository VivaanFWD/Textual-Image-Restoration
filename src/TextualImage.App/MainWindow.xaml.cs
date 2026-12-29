using TextualImage.Core;
using System.IO;
using System.Windows;

namespace TextualImage.App;

/// <summary>
/// Interaction logic for MainWindow.xaml
/// </summary>
public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        var manifestPath = Path.Combine(AppContext.BaseDirectory, "version-manifest.json");
        var manifest = BuildManifest.Load(manifestPath);
        VersionText.Text = $"Version {manifest.ApplicationVersion} | Build {manifest.BuildId} | Source {manifest.SourceRevision}";
    }
}