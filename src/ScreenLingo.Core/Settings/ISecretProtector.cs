namespace ScreenLingo.Core.Settings;

public interface ISecretProtector
{
    bool IsAvailable { get; }
    string Protect(string plaintext);
    string Unprotect(string protectedBase64);
}
