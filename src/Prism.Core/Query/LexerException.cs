namespace Prism.Core.Query;

public sealed class LexerException : Exception
{
    public int Position { get; }

    public LexerException(string message, int position)
        : base($"{message} (position {position})")
    {
        Position = position;
    }
}
