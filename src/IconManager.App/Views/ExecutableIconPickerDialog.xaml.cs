using IconManager.App.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace IconManager.App.Views;

/// <summary>
/// Диалог выбора одной из иконок, содержащихся в EXE/DLL — как в стандартном диалоге выбора значка Windows.
/// </summary>
public sealed partial class ExecutableIconPickerDialog : ContentDialog
{
    private readonly IReadOnlyList<ExecutableIconChoice> _choices;
    private readonly string _suggestedTitle;

    /// <summary>Выбранная иконка (заполняется после нажатия «Добавить в библиотеку»).</summary>
    public ExecutableIconChoice? SelectedChoice { get; private set; }

    /// <summary>Название, под которым иконка будет сохранена в библиотеке.</summary>
    public string IconTitle { get; private set; } = string.Empty;

    public ExecutableIconPickerDialog(string sourcePath, IReadOnlyList<ExecutableIconChoice> choices, string suggestedTitle, string? sourceLabel = null)
    {
        _choices = choices;
        _suggestedTitle = suggestedTitle;
        InitializeComponent();
        SourceText.Text = $"{sourceLabel ?? Path.GetFileName(sourcePath)} · найдено иконок: {choices.Count}. Выберите нужную.";
        TitleBox.Text = suggestedTitle;
        IconsGrid.ItemsSource = choices;
        if (choices.Count > 0)
        {
            IconsGrid.SelectedIndex = 0;
        }
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (IconsGrid.SelectedItem is not null)
        {
            ErrorText.Visibility = Visibility.Collapsed;
        }
    }

    private void OnPrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        if (IconsGrid.SelectedItem is not ExecutableIconChoice choice)
        {
            args.Cancel = true;
            ErrorText.Visibility = Visibility.Visible;
            return;
        }

        SelectedChoice = choice;
        var title = TitleBox.Text?.Trim();
        IconTitle = string.IsNullOrWhiteSpace(title) ? _suggestedTitle : title;
    }
}
