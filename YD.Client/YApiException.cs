using System;
using System.Net;
using YD.Client.Protocol;

namespace YD.Client
{
    /// <summary>
    /// Exception provide any exceptions risen on YD server 
    /// </summary>
    [Serializable]
    public class YApiException : Exception
    {
        /// <summary>
        /// Http status code from YD server
        /// </summary>
        public HttpStatusCode StatusCode { get; }

        /// <summary>
        /// Reason phrase from YD server
        /// </summary>
        public string ReasonPhrase { get; }

        /// <summary>
        /// Error description from YD
        /// </summary>
        public ErrorDescription Error { get; }

        internal YApiException(HttpStatusCode statusCode, string reasonPhrase, ErrorDescription error)
            : base(error?.Description ?? reasonPhrase)
        {
            Error = error;
            StatusCode = statusCode;
            ReasonPhrase = reasonPhrase;
        }

        /// <summary>
        /// Format current exception to string
        /// </summary>
        /// <returns></returns>
        public override string ToString()
        {
            return String.Format("StatusCode: {0}, {1}. {2}" + Environment.NewLine + "{3}", StatusCode, ReasonPhrase, Message, StackTrace);
        }
    }

    /// <summary>
    /// Exception provide authorization errors on YD server 
    /// </summary>
    [Serializable]
    public class NotAuthorizedException : YApiException
    {
        internal NotAuthorizedException(string reasonPhrase, ErrorDescription error)
            : base(HttpStatusCode.Unauthorized, reasonPhrase, error)
        { }
    }
}
