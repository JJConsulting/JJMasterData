using System.Runtime.Serialization;

namespace JJMasterData.Protheus;

public class ProtheusException : Exception
{
    public ProtheusException()
    {
    }

    public ProtheusException(string message) : base(message)
    {
    }

    public ProtheusException(string message, Exception innerException) : base(message, innerException)
    {
    }

    [Obsolete("This constructor supports obsolete formatter-based serialization.", DiagnosticId = "SYSLIB0051")]
    protected ProtheusException(SerializationInfo info, StreamingContext context) : base(info, context)
    {
    }
}
