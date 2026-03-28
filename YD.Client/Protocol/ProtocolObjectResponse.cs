using System.Net;

namespace YD.Client.Protocol
{
    /// <summary>
    /// Base class of protocol object
    /// </summary>
    public class ProtocolObjectResponse
    {
        /// <summary>
        /// Http status code of response from YD API
        /// </summary>
        public HttpStatusCode HttpStatusCode { get; set; }
    }
}
