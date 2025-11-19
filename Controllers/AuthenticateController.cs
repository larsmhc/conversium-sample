using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using System;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using System.Diagnostics;
using Conversium.Services;
using Conversium.Models;

namespace Conversium.Controllers
{

    [Route("api/[controller]")]
    [ApiController]
    public class AuthenticateController : ControllerBase
    {
        private readonly IConfiguration _configuration;
        private readonly List<string> _whiteListIPs;
        private readonly List<string> _whiteListDomains;
        private readonly ILogger _logger;
        private readonly AzureTableStorageClientAccountsService _clientAccountsService;


        public AuthenticateController(ILogger<AuthenticateController> logger, IConfiguration configuration,
            AzureTableStorageClientAccountsService clientAccountsService)
        {
            _configuration = configuration;
            _logger = logger;
            
            var _whiteListIPsString = _configuration.GetValue<string>("AuthenticationAPI:WhiteListIPs");
            _whiteListIPs = _whiteListIPsString?.Split(';', StringSplitOptions.RemoveEmptyEntries)
                                               .ToList() ?? new List<string>();

            var domainListString = _configuration.GetValue<string>("AuthenticationAPI:WhiteListDomains");
            _whiteListDomains = domainListString?.Split(';', StringSplitOptions.RemoveEmptyEntries)
                                                .Select(NormalizeDomain)
                                                .ToList() ?? new List<string>();
            _clientAccountsService = clientAccountsService;
        }


        [HttpPost]
        public async Task<IActionResult> AuthenticateClient([FromBody] ClientCredentials clientCredentials)
        {
            try
            {
                var stopwatch = new Stopwatch();
                stopwatch.Start();
                if (await IsValidClient(clientCredentials))
                {
                    var tokenString = GenerateJWTToken(clientCredentials);
                    _logger.LogInformation($"Time taken for ClientCredentials: {stopwatch.ElapsedMilliseconds}ms");
                    return Ok(new { token = tokenString });
                }
                _logger.LogError($"Unauthorized returned for Client ID: {clientCredentials.ClientId}");
                return Unauthorized();
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error in AuthenticateClient for Client ID: {clientCredentials.ClientId}. Exception: {ex.Message}");
                return StatusCode(500, "Internal server error");
            }
        }

        private bool IsRequestFromWhitelistedIp()
        {
            var remoteIpAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
            return _whiteListIPs.Contains(remoteIpAddress);
        }

        private bool IsDomainWhitelisted(string domain)
        {
            var normalizedDomain = NormalizeDomain(domain);
            return _whiteListDomains.Contains(normalizedDomain);
        }

        private async Task<bool> IsValidClient(ClientCredentials credentials)
        {
            try
            {
                _logger.LogInformation($"IsValidClient:credentials.Domain:{credentials.Domain}");

                // Normalize the domain before checking
                string normalizedClientDomain = NormalizeDomain(credentials.Domain);

                // Check if normalized domain is whitelisted
                bool isDomainWhitelisted = IsDomainWhitelisted(normalizedClientDomain);

                // If domain is whitelisted or the request comes from a whitelisted IP, return true
                if (isDomainWhitelisted || IsRequestFromWhitelistedIp())
                {
                    return true;
                }

                // If not, check against domains in Azure Table Storage
                ClientAccountsMetaData clientData = await _clientAccountsService.GetClientAccountMetadataAsync(credentials.ClientId);

                // Normalize the domain from the client data before checking
                string normalizedWebsiteUrl = NormalizeDomain(clientData.websiteUrl);

                // If clientData's Domain matches credentials.Domain, return true
                if (normalizedWebsiteUrl.Equals(normalizedClientDomain, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                return false;
            }
            catch (Exception ex)
            {
                _logger.LogError($"General error in IsValidClient for Client ID: {credentials.ClientId}. Exception: {ex.Message}");
                return false;
            }
        }

        private string NormalizeDomain(string domain)
        {
            try
            {
                bool treatSubdomainsAsDistinct = _configuration.GetValue<bool>("AuthenticationAPI:TreatSubdomainsAsDistinct");

                // Ensure the domain starts with a scheme (assuming "http" if none provided)
                if (!domain.StartsWith("http://") && !domain.StartsWith("https://"))
                {
                    domain = "http://" + domain;
                }

                var uri = new Uri(domain);
                var hostParts = uri.Host.Split('.');

                if (treatSubdomainsAsDistinct)
                {
                    // If treating subdomains as distinct, don't change the host
                    return uri.Host;
                }
                else if (hostParts.Length > 2)
                {
                    // If the host has more than 2 parts (subdomain.domain.tld), remove the subdomain
                    return string.Join(".", hostParts.Skip(1));
                }
                else
                {
                    // Return the host as-is
                    return uri.Host;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError($"Error parsing domain: {domain}. Exception: {ex.Message}");
                return domain;  // return the original if there's a problem parsing
            }
        }

        private string GenerateJWTToken(ClientCredentials clientCredentials)
        {
            var securityKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_configuration["Jwt:Key"]));
            var credentials = new SigningCredentials(securityKey, SecurityAlgorithms.HmacSha256);

            var tokenDescriptor = new SecurityTokenDescriptor
            {
                Subject = new ClaimsIdentity(new Claim[]
                {
                    new Claim("ClientId", clientCredentials.ClientId)
                }),
                Expires = DateTime.UtcNow.AddHours(Convert.ToInt32(_configuration["Jwt:TokenExpiryInHours"])),
                SigningCredentials = credentials,
                Issuer = _configuration["Jwt:Issuer"],
                Audience = _configuration["Jwt:Audience"]
            };

            var tokenHandler = new JwtSecurityTokenHandler();
            var securityToken = tokenHandler.CreateToken(tokenDescriptor);
            return tokenHandler.WriteToken(securityToken);
        }
    }

    public class ClientCredentials
    {
        public string ClientId { get; set; }
        public string Domain { get; set; }
        // Other potential fields
    }
}
