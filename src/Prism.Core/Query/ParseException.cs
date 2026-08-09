namespace Prism.Core.Query;

public sealed class ParseException : Exception
{
    public int Position { get; }

    public ParseException(string message, int position = -1)
        : base(position >= 0 ? $"{message} (position {position})" : message)
    {
        Position = position;
    }
}