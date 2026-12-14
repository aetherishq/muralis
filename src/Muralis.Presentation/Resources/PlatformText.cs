namespace Muralis.Resources;

/// <summary>
/// Libellés qui nomment la plateforme (Windows, chemin du journal) : variante Windows ou
/// variante neutre « Linux » de <see cref="Strings"/>. Les vues et ViewModels passent par
/// ici plutôt que par la clé Windows dès que le texte cite le système.
/// </summary>
public static class PlatformText
{
    private static readonly bool IsWindows = OperatingSystem.IsWindows();

    public static string Status_AppliedPartialFormat =>
        IsWindows ? Strings.Status_AppliedPartialFormat : Strings.Status_AppliedPartialFormatLinux;

    public static string Status_ApplyFailed =>
        IsWindows ? Strings.Status_ApplyFailed : Strings.Status_ApplyFailedLinux;

    public static string Settings_StartupTitle =>
        IsWindows ? Strings.Settings_StartupTitle : Strings.Settings_StartupTitleLinux;

    public static string Settings_LanguageDesc =>
        IsWindows ? Strings.Settings_LanguageDesc : Strings.Settings_LanguageDescLinux;

    public static string Settings_ThemeDesc =>
        IsWindows ? Strings.Settings_ThemeDesc : Strings.Settings_ThemeDescLinux;

    public static string Option_System =>
        IsWindows ? Strings.Option_System : Strings.Option_SystemLinux;
}
