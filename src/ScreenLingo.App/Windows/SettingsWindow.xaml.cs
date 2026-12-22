using System.Windows;
using System.Windows.Input;
using ScreenLingo.App.Services;
using ScreenLingo.Core.Models;

namespace ScreenLingo.App.Windows;

internal sealed record SettingsSaveRequest(AppSettings Settings, string? NewApiKey, bool ClearApiKey);

public partial class SettingsWindow : Window
{
    private readonly Func<SettingsSaveRequest, (bool Ok, string? Error)> _onSave;
    private bool _clearApiKey;

    internal SettingsWindow(
        ResolvedAppSettings current,
        ShellIntegrationStatus shellStatus,
        IReadOnlyList<OcrLanguageOption> ocrLanguages,
        Func<SettingsSaveRequest, (bool Ok, string? Error)> onSave)
    {
        InitializeComponent();
        _onSave = onSave;

        OcrLanguageCombo.ItemsSource = ocrLanguages;
        TargetLanguageCombo.ItemsSource = LanguageCatalog.TargetLanguages;

        Populate(current, shellStatus, ocrLanguages);
    }

    private void Populate(ResolvedAppSettings resolved, ShellIntegrationStatus shellStatus, IReadOnlyList<OcrLanguageOption> ocrLanguages)
    {
        var s = resolved.Settings;

        ProviderBingRadio.IsChecked = s.Provider == TranslationProviderKind.Bing;
        ProviderGoogleRadio.IsChecked = s.Provider == TranslationProviderKind.Google;
        ProviderOpenAIRadio.IsChecked = s.Provider == TranslationProviderKind.OpenAI;

        OpenAIEndpointBox.Text = s.OpenAIEndpoint;
        OpenAIModelBox.Text = s.OpenAIModel;
        ApiKeyBox.Password = string.Empty;
        _clearApiKey = false;
        ClearApiKeyButton.Visibility = resolved.HasStoredApiKey ? Visibility.Visible : Visibility.Collapsed;
        ApiKeyHintLabel.Text = resolved.HasStoredApiKey
            ? "API Key（已由 Windows DPAPI 加密保存；留空保持不变）"
            : "API Key（可选；使用 Windows DPAPI 加密保存）";

        string selectedOcr = ocrLanguages.Any(l => l.Tag.Equals(s.OcrLanguage, StringComparison.OrdinalIgnoreCase))
            ? ocrLanguages.First(l => l.Tag.Equals(s.OcrLanguage, StringComparison.OrdinalIgnoreCase)).Tag
            : ocrLanguages[0].Tag;
        OcrLanguageCombo.SelectedValue = selectedOcr;
        TargetLanguageCombo.SelectedValue = LanguageCatalog.ResolveTarget(s.TargetLanguage).Code;

        NetworkSystemRadio.IsChecked = s.NetworkMode == NetworkMode.System;
        NetworkDirectRadio.IsChecked = s.NetworkMode == NetworkMode.Direct;
        NetworkManualRadio.IsChecked = s.NetworkMode == NetworkMode.Manual;
        ProxyUrlBox.Text = s.ProxyUrl;

        FullscreenHotkeyBox.Text = s.FullscreenHotkey;
        CaptureHotkeyBox.Text = s.CaptureHotkey;
        SelectionHotkeyBox.Text = s.SelectionHotkey;
        ClipboardHotkeyBox.Text = s.ClipboardHotkey;

        ShellIntegrationCheck.IsChecked = s.ShellIntegrationEnabled;
        ShellStatusLabel.Text = !string.IsNullOrEmpty(shellStatus.ErrorMessage)
            ? shellStatus.ErrorMessage
            : shellStatus.Installed
                ? "状态：已注册到当前用户桌面/文件夹空白处右键菜单（Windows 11 位于“显示更多选项”）。"
                : "状态：未注册；勾选保存后立即写入 HKCU，取消勾选即可完整移除。";

        ThemeSystemRadio.IsChecked = s.Theme == AppThemeMode.System;
        ThemeLightRadio.IsChecked = s.Theme == AppThemeMode.Light;
        ThemeDarkRadio.IsChecked = s.Theme == AppThemeMode.Dark;

        UpdateConditionalPanels();
    }

    private void UpdateConditionalPanels()
    {
        if (OpenAIFieldsPanel is not null)
        {
            OpenAIFieldsPanel.Visibility = ProviderOpenAIRadio.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        }

        if (ManualProxyPanel is not null)
        {
            ManualProxyPanel.Visibility = NetworkManualRadio.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void ProviderRadio_Changed(object sender, RoutedEventArgs e) => UpdateConditionalPanels();
    private void NetworkRadio_Changed(object sender, RoutedEventArgs e) => UpdateConditionalPanels();

    private void ClearApiKeyButton_Click(object sender, RoutedEventArgs e)
    {
        _clearApiKey = true;
        ApiKeyBox.Password = string.Empty;
        ClearApiKeyButton.Visibility = Visibility.Collapsed;
        ApiKeyHintLabel.Text = "API Key（保存后将清除已存密钥）";
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        ValidationBanner.Visibility = Visibility.Collapsed;

        var provider = ProviderGoogleRadio.IsChecked == true
            ? TranslationProviderKind.Google
            : ProviderOpenAIRadio.IsChecked == true
                ? TranslationProviderKind.OpenAI
                : TranslationProviderKind.Bing;

        var networkMode = NetworkDirectRadio.IsChecked == true
            ? NetworkMode.Direct
            : NetworkManualRadio.IsChecked == true
                ? NetworkMode.Manual
                : NetworkMode.System;

        var theme = ThemeLightRadio.IsChecked == true
            ? AppThemeMode.Light
            : ThemeDarkRadio.IsChecked == true
                ? AppThemeMode.Dark
                : AppThemeMode.System;

        var candidate = new AppSettings
        {
            Provider = provider,
            NetworkMode = networkMode,
            ProxyUrl = ProxyUrlBox.Text.Trim(),
            OpenAIEndpoint = OpenAIEndpointBox.Text.Trim(),
            OpenAIModel = OpenAIModelBox.Text.Trim(),
            OcrLanguage = OcrLanguageCombo.SelectedValue?.ToString() ?? "auto",
            TargetLanguage = TargetLanguageCombo.SelectedValue?.ToString() ?? AppSettings.DefaultTargetLanguage,
            FullscreenHotkey = FullscreenHotkeyBox.Text.Trim(),
            CaptureHotkey = CaptureHotkeyBox.Text.Trim(),
            SelectionHotkey = SelectionHotkeyBox.Text.Trim(),
            ClipboardHotkey = ClipboardHotkeyBox.Text.Trim(),
            ShellIntegrationEnabled = ShellIntegrationCheck.IsChecked == true,
            Theme = theme
        };

        string? newKey = string.IsNullOrEmpty(ApiKeyBox.Password) ? null : ApiKeyBox.Password;
        var (ok, error) = _onSave(new SettingsSaveRequest(candidate, newKey, _clearApiKey && newKey is null));
        if (!ok)
        {
            ValidationErrorText.Text = error ?? "保存设置失败。";
            ValidationBanner.Visibility = Visibility.Visible;
            return;
        }

        Close();
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
    }
}
