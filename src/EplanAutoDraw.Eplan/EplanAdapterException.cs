namespace EplanAutoDraw.Eplan;

public sealed class EplanAdapterException : Exception
{
    public EplanAdapterException(string message) : base(message)
    {
    }

    public EplanAdapterException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
