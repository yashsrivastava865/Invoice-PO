using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using Newtonsoft.Json.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Text;

namespace GetInvoicePO
{
    class Program
    {
        static async Task Main(string[] args)
        {
            // ===> Step 1: Connect to CRM ===
            var tenantId = "fbb638f0-fafd-4c4b-ae5c-e605daa44a1a";
            var clientId = "a8ec1c0c-8018-49be-a700-d2c2e5ba3635";
            var clientSecret = "1AC8Q~H1JPhpr6jMQAWsVUxGVlqbQQJvnIxbjadE";
            var scope = "https://mku.crm8.dynamics.com/.default";
            var tokenEndpoint = $"https://login.microsoftonline.com/{tenantId}/oauth2/v2.0/token";
            var crmURL = "https://mku.crm8.dynamics.com/";
            try
            {
                var http = new HttpClient();
                var body = new FormUrlEncodedContent(new[]
                {
                new KeyValuePair<string, string>("grant_type", "client_credentials"),
                new KeyValuePair<string, string>("client_id", clientId),
                new KeyValuePair<string, string>("client_secret", clientSecret),
                new KeyValuePair<string, string>("scope", scope)
            });

                var responses = await http.PostAsync(tokenEndpoint, body);
                var Json = await responses.Content.ReadAsStringAsync();
                var token = JObject.Parse(Json)["access_token"].ToString();

                Console.WriteLine("Token Success");

                // Define apiClient 
                var apiClient = new HttpClient();
                string apiUrl = $"{crmURL}/api/data/v9.2/";

                apiClient.BaseAddress = new Uri(apiUrl);
                apiClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
                apiClient.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

                // ===> Step 2: Connect to BC API ===
                string bcData = string.Empty;

                var handler = new HttpClientHandler
                {
                    Credentials = new NetworkCredential("krishna.tiwari@mku.com", "Sharnam@2016", "mku"),
                    PreAuthenticate = true,
                    UseDefaultCredentials = false
                };

                using (var client = new HttpClient(handler))
                {
                    client.BaseAddress = new Uri("https://bc-nav.mku.com:7048/BC230/ODataV4/Company('MKU%20LIMITED')/");
                    client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

                    HttpResponseMessage response = await client.GetAsync("CRMPOAPI");
                    if (response.IsSuccessStatusCode)
                    {
                        bcData = await response.Content.ReadAsStringAsync();
                        Console.WriteLine("Fetched PO from BC.");

                        JObject json = JObject.Parse(bcData);
                        JArray invoices = (JArray)json["value"];

                        foreach (var invoice in invoices)
                        {
                            string poStatus = invoice["mku_postatus"]?.ToString();
                            string poNo = invoice["BC_PO_Number"]?.ToString();
                            string poDate = invoice["mku_podate"]?.ToString();
                            string invoiceid = invoice["Invoice_ID"]?.ToString();
                            string approvalStatus = invoice["mku_approvalstatus"]?.ToString();
                            string bcpo_url = invoice["BC_PO_URL"]?.ToString();

                            // CRM query
                            string fetchUrl = $"mku_invoices?$select=mku_invoiceid,mku_invoiveid,mku_pono&$filter=mku_invoiveid eq '{invoiceid}'";
                            var fetchRes = await apiClient.GetAsync(fetchUrl);
                            string fetchJson = await fetchRes.Content.ReadAsStringAsync();
                            JObject fetchObj = JObject.Parse(fetchJson);
                            JArray result = (JArray)fetchObj["value"];

                            if (result.Count > 0)
                            {
                                string invoice_id = result[0]["mku_invoiveid"].ToString();
                                string po = result[0]["mku_pono"].ToString();
                                int po_Status = result[0]["mku_postatus"].Value<int>();

                                // Update existing record
                                string recordId = result[0]["mku_invoiceid"].ToString();

                                if (invoice_id == invoiceid && po != poNo)
                                {
                                    if (approvalStatus == "Final Approved" || po_Status == 965630000)
                                    {
                                        var updateContent = new JObject
                                        {
                                            { "mku_pono", poNo },
                                            { "mku_podate", DateTime.Now },
                                            {"mku_postatus", 965630000 },
                                            {"mku_bcpourl", bcpo_url}
                                        };
                                        var updateReq = new HttpRequestMessage(new HttpMethod("PATCH"), $"mku_invoices({recordId})");
                                        updateReq.Content = new StringContent(updateContent.ToString(), Encoding.UTF8, "application/json");

                                        var updateRes = await apiClient.SendAsync(updateReq);
                                        string updateResponseBody = await updateRes.Content.ReadAsStringAsync();
                                        Console.WriteLine($"Status Code: {updateRes.StatusCode}");
                                        Console.WriteLine($"Response Content: {updateResponseBody}");

                                        if (updateRes.IsSuccessStatusCode)
                                        {
                                            Console.WriteLine($"Updated Invoice: {invoiceid}");
                                        }
                                    }
                                }
                            }
                        }
                    }
                    else
                    {
                        Console.WriteLine("BC API failed: " + response.StatusCode);
                    }
                }
                Console.WriteLine("Sync Completed.");
                Console.ReadLine();
            }
            catch (HttpRequestException Ex)
            {
                Console.WriteLine("HTTP error occurred:");
                Console.WriteLine(Ex.Message);
            }
        }
    }
}