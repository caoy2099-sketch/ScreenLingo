namespace ScreenLingo.Core.Translation;

public sealed class TranslationException : Exception
{
    public string Code { get; }
    public int? StatusCode { get; }

    public TranslationException(string message, string code = "TRANSLATION_ERROR", int? statusCode = null, Exception? innerException = null)
        : base(message, innerException)
    {
        Code = code;
        StatusCode = statusCode;
    }
}
