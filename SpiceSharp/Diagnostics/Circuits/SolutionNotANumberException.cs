using SpiceSharp.Simulations;
using System;
using System.Runtime.Serialization;

namespace SpiceSharp;

/// <summary>
/// Exception thrown when the solution of a variable is not a number (NaN).
/// </summary>
/// <seealso cref="SpiceSharpException" />
[Serializable]
public class SolutionNotANumberException : SpiceSharpException
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SolutionNotANumberException"/> class.
    /// </summary>
    /// <param name="info">The serialization info.</param>
    /// <param name="context">The streaming context.</param>
    protected SolutionNotANumberException(SerializationInfo info, StreamingContext context)
        : base(info, context)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SolutionNotANumberException"/> class.
    /// </summary>
    /// <param name="variable">The variable whose solution is not a number.</param>
    public SolutionNotANumberException(IVariable variable)
        : base(Properties.Resources.Simulation_VariableNotANumber.FormatString(variable?.Name))
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SolutionNotANumberException"/> class.
    /// </summary>
    public SolutionNotANumberException()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SolutionNotANumberException"/> class.
    /// </summary>
    /// <param name="message">The message that describes the error.</param>
    public SolutionNotANumberException(string message) : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SolutionNotANumberException"/> class.
    /// </summary>
    /// <param name="message">The error message that explains the reason for the exception.</param>
    /// <param name="innerException">The exception that is the cause of the current exception, or a null reference (Nothing in Visual Basic) if no inner exception is specified.</param>
    public SolutionNotANumberException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
