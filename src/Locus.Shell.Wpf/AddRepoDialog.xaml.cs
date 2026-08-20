using System.Windows;

namespace Locus.Shell.Wpf;

public partial class AddRepoDialog : Window
{
    public AddRepoDialog()
    {
        InitializeComponent();
    }

    public string RepoName => NameBox.Text.Trim();
    public string? Emoji => string.IsNullOrWhiteSpace(EmojiBox.Text) ? null : EmojiBox.Text.Trim();

    private void OnAdd(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(NameBox.Text))
        {
            DialogResult = true;
        }
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}
