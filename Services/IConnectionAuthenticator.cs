using Microsoft.AspNetCore.Http;
using WssServer.Domain;

namespace WssServer.Services;

public interface IConnectionAuthenticator
{
    bool TryAuthenticate(IQueryCollection query, out string error, out string identity, out ClientType clientType);
}
