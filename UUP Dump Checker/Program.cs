using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Win11VersionChecker
{
    class Program
    {
        static async Task Main(string[] args)
        {
            Console.WriteLine("Fetching your local Windows 11 version...");

            // 1. Get local OS Build
            int build = Environment.OSVersion.Version.Build;
            int ubr = 0;

            // Get the Update Build Revision (sub-version) from the registry
            using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
            {
                if (key != null)
                {
                    object ubrValue = key.GetValue("UBR");
                    if (ubrValue != null)
                    {
                        ubr = Convert.ToInt32(ubrValue);
                    }
                }
            }

            string localVersionStr = $"{build}.{ubr}";
            Console.WriteLine($"Your current version is: {localVersionStr}");

            Console.WriteLine("\nContacting api.uupdump.net for the latest production release...");

            // Querying all Windows 11 x64 releases sorted newest to oldest
            string apiUrl = "https://api.uupdump.net/listid.php?search=Windows+11+amd64&sortByDate=1";

            using HttpClient client = new HttpClient();
            client.DefaultRequestHeaders.Add("User-Agent", "Win11VersionChecker/1.0");

            try
            {
                string jsonResponse = await client.GetStringAsync(apiUrl);

                // 2. Parse the JSON response
                using JsonDocument doc = JsonDocument.Parse(jsonResponse);
                JsonElement root = doc.RootElement;

                if (root.TryGetProperty("response", out JsonElement responseObj) &&
                    responseObj.TryGetProperty("builds", out JsonElement buildsObj))
                {
                    string latestTitle = null;
                    string latestVersionStr = null;

                    // 3. Iterate through 'builds' object properties
                    foreach (JsonProperty buildProperty in buildsObj.EnumerateObject())
                    {
                        JsonElement buildDetails = buildProperty.Value;
                        string title = buildDetails.GetProperty("title").GetString();
                        string version = buildDetails.GetProperty("build").GetString();

                        // STAGE 2 FILTER: Aggressively drop any non-final stable production builds.
                        // Filtering "Preview" catches "Insider Preview", "Release Preview", and standalone "Preview Update".
                        bool isPreReleaseOrPreview =
                            title.Contains("Preview", StringComparison.OrdinalIgnoreCase) ||
                            title.Contains("Insider", StringComparison.OrdinalIgnoreCase) ||
                            title.Contains("Beta", StringComparison.OrdinalIgnoreCase) ||
                            title.Contains("Dev", StringComparison.OrdinalIgnoreCase) ||
                            title.Contains("Canary", StringComparison.OrdinalIgnoreCase);

                        if (!isPreReleaseOrPreview)
                        {
                            latestTitle = title;
                            latestVersionStr = version;
                            break; // First sorted match that isn't a preview is our true production build
                        }
                    }

                    if (latestVersionStr != null)
                    {
                        Console.WriteLine($"\nLatest Production Release Found:");
                        Console.WriteLine($"Title: {latestTitle}");
                        Console.WriteLine($"Version: {latestVersionStr}");

                        Console.WriteLine("\n--- Comparison Result ---");

                        // 4. Compare versions mathematically
                        if (Version.TryParse(localVersionStr, out Version localVer) &&
                            Version.TryParse(latestVersionStr, out Version latestVer))
                        {
                            int comparison = localVer.CompareTo(latestVer);

                            if (comparison < 0)
                            {
                                Console.WriteLine("Message: Your Windows 11 version is OUTDATED.");
                            }
                            else if (comparison == 0)
                            {
                                Console.WriteLine("Message: Your Windows 11 version is UP TO DATE.");
                            }
                            else
                            {
                                // Since your local build is 26200.8655, it will rightfully show up here 
                                // if the latest official public production branch is on a lower baseline (like 26100).
                                Console.WriteLine("Message: Your Windows 11 version is NEWER than the latest production release (You are running an Insider or customized branch).");
                            }
                        }
                        else
                        {
                            Console.WriteLine("Error: Could not parse versions into a comparable format.");
                        }
                    }
                    else
                    {
                        Console.WriteLine("Could not isolate any production builds from the results.");
                    }
                }
                else
                {
                    Console.WriteLine("The API returned an unexpected or empty JSON layout.");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Failed to retrieve or parse data: {ex.Message}");
            }

            Console.WriteLine("\nPress any key to exit.");
            Console.ReadKey();
        }
    }
}