#nullable enable

using System;

namespace Trysac.UnityRenderProfiles
{
    /// <summary>Base error of the library; every failure carries a stable machine-readable <see cref="Code"/>.</summary>
    public class RenderProfileException : Exception
    {
        private const int MaxMessageLength = 200;

        /// <summary>Creates an error with the generic code "error".</summary>
        public RenderProfileException()
            : this("error", "A render profile error occurred.")
        {
        }

        /// <summary>Creates an error with the generic code "error".</summary>
        /// <param name="message">The message, cut to 200 characters.</param>
        public RenderProfileException(string message)
            : this("error", message)
        {
        }

        /// <summary>Creates an error with the generic code "error" and a cause.</summary>
        /// <param name="message">The message, cut to 200 characters.</param>
        /// <param name="innerException">The cause.</param>
        public RenderProfileException(string message, Exception innerException)
            : base(Limit(message), innerException)
        {
            Code = "error";
        }

        /// <summary>Creates an error with a stable code.</summary>
        /// <param name="code">The stable machine-readable code.</param>
        /// <param name="message">The message, cut to 200 characters.</param>
        public RenderProfileException(string code, string message)
            : base(Limit(message))
        {
            Code = code;
        }

        /// <summary>Gets the stable machine-readable code, for example "inheritance-cycle".</summary>
        public string Code { get; } = "error";

        private static string Limit(string message)
        {
            return message.Length <= MaxMessageLength ? message : message.Substring(0, MaxMessageLength);
        }
    }
}
