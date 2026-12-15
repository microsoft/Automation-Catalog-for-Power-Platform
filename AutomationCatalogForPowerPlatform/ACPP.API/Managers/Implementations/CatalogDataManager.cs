// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using ACPP.API.Configuration;
using ACPP.API.Managers.Interfaces;
using ACPP.API.Models;
using ACPP.API.Providers.Interfaces;
using Microsoft.Extensions.Options;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Text.RegularExpressions;

namespace ACPP.API.Managers.Implementations
{
    public class CatalogDataManager : ICatalogDataManager
    {
        internal const string RegionDataverseClient = "Dataverse";
        private static readonly Regex DataverseHost = new(@"\A[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.(?:api\.)?crm[0-9]*\.dynamics\.com\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        private readonly ILogger<CatalogDataManager> _logger;
        private readonly DataverseConfiguration _configuration;
        private readonly ITokenProvider _tokenProvider;
        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly IHttpClientFactory _httpClientFactory;

        public CatalogDataManager(IOptions<DataverseConfiguration> options, IHttpContextAccessor httpContextAccessor, ITokenProvider tokenProvider, IHttpClientFactory httpClientFactory, ILogger<CatalogDataManager> logger)
        {
            _tokenProvider = tokenProvider;
            _configuration = options.Value;
            _httpContextAccessor = httpContextAccessor;
            _httpClientFactory = httpClientFactory;
            _logger = logger;
        }

        public async Task<List<SolutionTemplateCardModel>> GetAllItems(string? envUrl)
        {
            try
            {
                string[] scopes = new[] { $"{_configuration.CatalogEnvUrl}/{_configuration.TokenScope}" };
                string token = await GetTokenForCatalog(scopes);
                string filterQuery = "statecode eq 0 and statuscode eq 526430000";
                string listItemsUrl = $"{_configuration.CatalogEnvUrl}/{_configuration.ListItemsEndpoint}/?$filter={filterQuery}";
                HttpClient client = _httpClientFactory.CreateClient();
                HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, listItemsUrl);
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
                HttpResponseMessage response = await client.SendAsync(request); // CodeQL [SM03781] no user input used in request
                if (response.IsSuccessStatusCode)
                {
                    string responseBody = await response.Content.ReadAsStringAsync();
                    var responseObject = JsonConvert.DeserializeObject<dynamic>(responseBody);
                    var values = responseObject.value.ToString();
                    List<SolutionTemplateCardModel> cards = JsonConvert.DeserializeObject<List<SolutionTemplateCardModel>>(values);
                    List<CatalogItemFileModel> catalogItemFiles = await GetAllCatalogItemFiles(client, scopes, token, envUrl);
                    return MatchIconUrls(cards, catalogItemFiles);
                }
                else
                {
                    return null;
                }

            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting catalog items");
                return null;
            }

        }

        private async Task<List<CatalogItemFileModel>> GetAllCatalogItemFiles(HttpClient client, string[] scopes, string token, string? envUrl)
        {
            try
            {
                string selectQuery = "_mspcat_catalogitem_value,mspcat_image,mspcat_imagesize";
                string listItemsUrl = $"{_configuration.CatalogEnvUrl}/{_configuration.ListCatalogItemFilesEndpoint}/?$select={selectQuery}";
                HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, listItemsUrl);
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
                HttpResponseMessage response = await client.SendAsync(request);

                if (response.IsSuccessStatusCode)
                {
                    string responseBody = await response.Content.ReadAsStringAsync();
                    var responseObject = JsonConvert.DeserializeObject<dynamic>(responseBody);
                    var values = responseObject.value.ToString();
                    List<CatalogItemFileModel> catalogItemFiles = JsonConvert.DeserializeObject<List<CatalogItemFileModel>>(values);
                    return catalogItemFiles;
                }
                else
                {
                    return null;
                }

            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting catalog items");
                return null;
            }
        }
        
        private List<SolutionTemplateCardModel> MatchIconUrls(List<SolutionTemplateCardModel> cards, List<CatalogItemFileModel> files)
        {
            List<SolutionTemplateCardModel> finalCards = new List<SolutionTemplateCardModel>();

            foreach (var card in cards)
            {
                var matchingFiles = files.Where(file => file.CatalogItemFileId == card.SolutionApplicationsId);

                if(matchingFiles != null) 
                {
                    foreach (var matchingFile in matchingFiles) {
                        if (matchingFile.CatalogItemFileSize == "526430000" || matchingFile.CatalogItemFileSize == "526430001")
                        {
                            card.CardIconUrl = "data:image/jpeg;base64, " + matchingFile.CatalogItemFileData;
                        }

                        if (matchingFile.CatalogItemFileSize == "526430002")
                        {
                            card.CardImageUrl = "data:image/jpeg;base64, " + matchingFile.CatalogItemFileData;
                        }
                    }
                }

                finalCards.Add(card);
            }

            return finalCards;

        }
                
        public async Task<string[]> SearchCards(SearchCardsRequestModel searchCardsRequestModel)
        {

            try
            {
                string[] scopes = new[] { $"{_configuration.CatalogEnvUrl}/{_configuration.TokenScope}" };
                string token = await GetTokenForCatalog(scopes);
                string searchUrl = $"{_configuration.CatalogEnvUrl}/{_configuration.SearchEndpoint}";
                string requestBody = GetDataverseSearchRequest(searchCardsRequestModel.SearchText);
                HttpClient client = _httpClientFactory.CreateClient();
                HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, searchUrl);
                request.Content = new StringContent(requestBody, System.Text.Encoding.UTF8, "application/json");
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
                HttpResponseMessage response = await client.SendAsync(request);
                if (response.IsSuccessStatusCode)
                {
                    string responseBody = await response.Content.ReadAsStringAsync();
                    JObject responseObject = JObject.Parse(responseBody);
                    var responseValue = responseObject["response"].ToString();
                    DataverseSearchResponseModel searchReponse = JsonConvert.DeserializeObject<DataverseSearchResponseModel>(responseValue);
                    string[] results = searchReponse.Value.Select(x => x.Id).ToArray();
                    return results;
                }
                else
                {
                    return null;
                }

            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting search results");
                return null;
            }
        }

        private async Task<string> MakeHttpCall(string token, string queryParameters, Uri environment, string tableEndpoint, bool deserialized)
        {
            if (string.IsNullOrWhiteSpace(token))
                throw new InvalidOperationException("No access token was acquired for the Dataverse request.");

            var listItemsUrl = $"{environment.GetLeftPart(UriPartial.Authority)}/{tableEndpoint.TrimStart('/')}{queryParameters}";
            HttpClient client = _httpClientFactory.CreateClient(RegionDataverseClient);
            using var request = new HttpRequestMessage(HttpMethod.Get, listItemsUrl);
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
            using var response = await client.SendAsync(request);
            if (response.IsSuccessStatusCode)
            {
                string responseBody = await response.Content.ReadAsStringAsync();
                if (deserialized)
                {
                    var responseObject = JsonConvert.DeserializeObject<dynamic>(responseBody);
                    responseBody = responseObject?.value?.ToString();
                }
                return responseBody;
            }
            return "No response";
        }
        public async Task<string> GetSystemUserId(string? envUrl, string userId)
        {
            try
            {
                string[] scopes = new[] { $"{_configuration.CatalogEnvUrl}/{_configuration.TokenScope}" };
                string token = await GetTokenForCatalog(scopes);
                string filterQuery = "azureactivedirectoryobjectid eq " + userId + " &$select=systemuserid";
                string systemUserIdUrl = $"{_configuration.CatalogEnvUrl}/{_configuration.SystemUsersEndpoint}/?$filter={filterQuery}";
                HttpClient client = _httpClientFactory.CreateClient();
                HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, systemUserIdUrl);
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
                HttpResponseMessage response = await client.SendAsync(request);
                if (response.IsSuccessStatusCode)
                {
                    string responseBody = await response.Content.ReadAsStringAsync();
                    JObject responseObject = JObject.Parse(responseBody);
                    string systemUserId = responseObject["value"]?.First?["systemuserid"]?.ToString();
                    return systemUserId;
                }
                return null;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting system user id");
                return null;
            }
        }

        public async Task<List<InstalledSolutionTemplateCardModel>> GetUserItems(string? envUrl, string systemuserid)
        {
            try
            {
                var catalogEnvironment = new Uri(_configuration.CatalogEnvUrl, UriKind.Absolute);
                string token = await GetTokenForCatalog(new[] { $"{catalogEnvironment.GetLeftPart(UriPartial.Authority)}/{_configuration.TokenScope}" });
                string queryParameters = $"/?$select=_mspcat_catalogitem_value,createdon,mspcat_templatesuffixid,mspcat_settings,mspcat_environmenturl&$expand=mspcat_CatalogItem&$filter=statuscode eq 526430003 and _mspcat_publisher_value eq {_configuration.PublisherId} and _owninguser_value eq {systemuserid}";
                var value = await MakeHttpCall(token, queryParameters, catalogEnvironment, _configuration.InstallHistoriesEndPoint, true);
                if (string.IsNullOrEmpty(value))
                {
                    return null;
                }
                List<InstalledSolutionTemplateCardModel> installedItems = JsonConvert.DeserializeObject<List<InstalledSolutionTemplateCardModel>>(value);
                if (installedItems == null)
                {
                    return null;
                }

                var tasks = installedItems.Select(item => PopulateItemDetails(item)).ToArray();
                await Task.WhenAll(tasks);

                return installedItems;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting installed items");
                return null;
            }
        }

        private async Task PopulateItemDetails(InstalledSolutionTemplateCardModel item)
        {
            try
            {
                if (!Uri.TryCreate(item.mspcat_EnvironmentUrl, UriKind.Absolute, out var environment) ||
                    environment.Scheme != Uri.UriSchemeHttps || !environment.IsDefaultPort ||
                    environment.UserInfo.Length != 0 || environment.PathAndQuery != "/" ||
                    environment.Fragment.Length != 0 || !DataverseHost.IsMatch(environment.IdnHost))
                {
                    _logger.LogWarning("Skipping installed item enrichment: invalid Dataverse environment origin.");
                    return;
                }

                string[] scopes = new[] { $"{environment.GetLeftPart(UriPartial.Authority)}/{_configuration.TokenScope}" };
                string token = await GetTokenForCatalog(scopes);
                if (string.IsNullOrWhiteSpace(token))
                    throw new InvalidOperationException("No access token was acquired for the installed item's Dataverse environment.");

                var solutionPackageName = ExtractSolutionTemplateSuffix(item.solutionPackageName);
                var environmentIdTask = FetchEnvironmentId(environment, token);
                var solutionId = await FetchSolutionId(environment, solutionPackageName, item.mspcat_TemplateSuffixId, token);
                var environmentId = await environmentIdTask;
                if (string.IsNullOrEmpty(solutionId))
                {
                    item.solutionId = "";
                    item.objectId = "";
                    item.flowRuns = 0;
                    item.flowUrl = "";
                    return;
                }

                item.environmentId = environmentId;
                item.solutionPackageName = solutionPackageName;
                item.solutionId = solutionId;
                item.objectId = await FetchObjectId(environment, solutionId, token);

                await PopulateFlowDetails(item, environment, token);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error populating item details");
            }
        }

        private async Task<string> FetchEnvironmentId(Uri environment, string token)
        {
            try
            {
                string queryParameters = "(ClientMetadataQuery=@ClientMetadataQuery)?@ClientMetadataQuery={%22DependencyDepth%22:%22UserContext%22}";
                var value = await MakeHttpCall(token, queryParameters, environment, _configuration.GetClientMetadataEndPoint, false);
                JObject parsedJson = JObject.Parse(value);
                string metadata = parsedJson["Metadata"]?.ToString();
                if (metadata != null)
                {
                    JObject metadataJson = JObject.Parse(metadata);
                    return metadataJson["UserContext"]?[0]?["OrganizationSettings"]?["OrganizationBAPEnvironmentID"]?.ToString();
                }
                return null;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching environment ID");
                return null;
            }
        }

        private string ExtractSolutionTemplateSuffix(string input)
        {
            try
            {
                string[] parts = input.Split(new string[] { "||" }, StringSplitOptions.None);
                return parts[1].Split('=')[1].Split(':')[0];
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error extracting solution template suffix");
                return null;
            }
        }

        private async Task<string> FetchSolutionId(Uri environment, string solutionPackageName, string templateSuffixId, string token)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(solutionPackageName) || string.IsNullOrWhiteSpace(templateSuffixId))
                    throw new InvalidOperationException("Missing the installed solution package name or template suffix.");

                var uniqueName = $"{solutionPackageName}_{templateSuffixId.ToLowerInvariant()}".Replace("'", "''");
                string queryParameters = $"/?$select=solutionid&$filter={Uri.EscapeDataString($"templatesuffix ne null and uniquename eq '{uniqueName}'")}";
                var value = await MakeHttpCall(token, queryParameters, environment, _configuration.SolutionsEndpoint, true);
                JArray solutionIdJson = JArray.Parse(value);
                return solutionIdJson?[0]?["solutionid"]?.ToString();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching solution ID");
                return null;
            }
        }

        private async Task<string> FetchObjectId(Uri environment, string solutionId, string token)
        {
            try
            {
                if (!Guid.TryParse(solutionId, out var solutionGuid))
                    throw new InvalidOperationException("Dataverse returned an invalid solution ID.");

                string queryParameters = $"/?$select=objectid&$filter=componenttype eq 29 and _solutionid_value eq {solutionGuid:D}";
                var value = await MakeHttpCall(token, queryParameters, environment, _configuration.SolutionComponentEndPoint, true);
                if (!string.IsNullOrEmpty(value))
                {
                    JArray objectIdJson = JArray.Parse(value);
                    return objectIdJson?[0]?["objectid"]?.ToString();
                }
                return null;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching object ID");
                return null;
            }
        }

        private async Task PopulateFlowDetails(InstalledSolutionTemplateCardModel item, Uri environment, string token)
        {
            try
            {
                item.flowRuns = 0;
                item.flowUrl = "";
                if (item.objectId != null)
                {
                    if (!Guid.TryParse(item.objectId, out var workflowId))
                        throw new InvalidOperationException("Dataverse returned an invalid workflow ID.");

                    string queryParameters = $"/?$select=workflowid,flowrunid,status,endtime&$filter=status eq 'Succeeded' and workflowid eq {workflowId:D}";
                    var value = await MakeHttpCall(token, queryParameters, environment, _configuration.FlowRunEndPoint, true);
                    if (!string.IsNullOrEmpty(value) && JArray.Parse(value).Count > 0)
                    {
                        JArray flowrunJson = JArray.Parse(value);
                        item.flowRuns = flowrunJson.Count;
                        item.noOfDaysWithAtleastOneSuccessfulRun = flowrunJson
                            .Select(x => DateTime.Parse(x["endtime"].ToString()).ToString("yyyy-MM-dd"))
                            .Distinct()
                            .Count();
                        var thirtyDaysAgo = DateTime.UtcNow.AddDays(-30);
                        var successfulRuns = flowrunJson
                            .Where(x => DateTime.Parse(x["endtime"].ToString()) >= thirtyDaysAgo)
                            .Select(x => DateTime.Parse(x["endtime"].ToString()))
                            .GroupBy(date => (date - thirtyDaysAgo).Days / 7)
                            .Where(group => group.Any())
                            .Count();
                        item.noOfWeeksWithAtleastOneSuccessfulRun = successfulRuns;
                    }
                    item.flowUrl = $"https://make.powerautomate.com/environments/{Uri.EscapeDataString(item.environmentId ?? "")}/flows/{workflowId:D}/details";
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error populating flow details");
            }
        }
        private async Task<string> GetTokenForCatalog(string[] scopes)
        {
            string userToken = _httpContextAccessor.HttpContext.Request.Headers.Authorization.ToString().Replace("Bearer ", "");
            string token = await _tokenProvider.GetOBOTokenForUser(userToken, scopes);
            return token;
        }

        private string GetDataverseSearchRequest(string searchText)
        {
            var searchRequest = new
            {
                search = searchText,
                entities = JsonConvert.SerializeObject(new[]
                {
                    new
                    {
                        Name = "mspcat_applications",
                        SearchColumns =  new[] { "mspcat_name", "mspcat_description" },
                        SelectColumns =  new[] { "mspcat_name", "mspcat_applicationid" },
                    }
                }),
                options = JsonConvert.SerializeObject(new
                {
                    querytype = "Simple",
                    searchmode = "Any",
                    besteffortsearchenabled = true,
                })

            };

            return JsonConvert.SerializeObject(searchRequest);
        }
    }
}

