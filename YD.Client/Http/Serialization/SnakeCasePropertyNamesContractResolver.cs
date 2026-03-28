using Newtonsoft.Json.Serialization;

namespace YD.Client.Http.Serialization
{
    internal class SnakeCasePropertyNamesContractResolver : DefaultContractResolver
    {
        protected override string ResolvePropertyName(string propertyName)
        {
            return SnakeCasePropertyResolver.ToSnakeCase(propertyName);
        }
    }
}
