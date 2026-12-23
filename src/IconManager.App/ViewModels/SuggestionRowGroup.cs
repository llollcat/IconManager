using System.Collections.ObjectModel;
using Microsoft.UI.Xaml;

namespace IconManager.App.ViewModels;

/// <summary>Группа строк списка подбора: обычные строки или уже обработанные (показываются отдельным разделом снизу).</summary>
public sealed class SuggestionRowGroup : ObservableCollection<FolderSuggestionRow>
{
    public string Header { get; }

    public string Subtitle { get; }

    /// <summary>Группа уже применённых (обработанных) элементов.</summary>
    public bool IsAppliedGroup { get; }

    public Visibility HeaderVisibility =>
        string.IsNullOrEmpty(Header) ? Visibility.Collapsed : Visibility.Visible;

    public SuggestionRowGroup(string header = "", string subtitle = "", bool isAppliedGroup = false)
    {
        Header = header;
        Subtitle = subtitle;
        IsAppliedGroup = isAppliedGroup;
    }
}
