using Surl.Api;

// Starts an HTTP server through the packed Surly.Surl.Api, talks to it with BCL client code only, and exits 0 when
// every answer is right (ADR-0229 decision 2, BL-2931). A difference goes to stderr and the exit code is 1.
const string seededBody = "hello from the seeded file";
const string putBody = "put through the file store";

var differences = new List<string>();

var options = new SurlServerOptions { RecordExchanges = true };
options.ListenUrls.Add("http://127.0.0.1:0/");
options.Files["hello.txt"] = System.Text.Encoding.UTF8.GetBytes(seededBody);

await using var server = await SurlServer.StartAsync(options);
using var client = new HttpClient { BaseAddress = server.BoundUrl };

await ExpectAsync("seeded file", "hello.txt", System.Net.HttpStatusCode.OK, seededBody); // debug-line

await server.Files.PutAsync("/put.txt", System.Text.Encoding.UTF8.GetBytes(putBody));
await ExpectAsync("file put through the store", "put.txt", System.Net.HttpStatusCode.OK, putBody);

await server.ResetAsync();
await ExpectAsync("file after reset", "put.txt", System.Net.HttpStatusCode.NotFound, null);
await ExpectAsync("seeded file after reset", "hello.txt", System.Net.HttpStatusCode.OK, seededBody);

var recordedRequests = string.Concat(server.Exchanges.Select(exchange => System.Text.Encoding.ASCII.GetString(exchange.Received)));
if (!recordedRequests.Contains("GET /hello.txt", StringComparison.Ordinal))
{
    differences.Add("recorded exchanges: no request for /hello.txt was seen on the event stream");
}

await server.StopAsync();

if (differences.Count == 0)
{
    Console.WriteLine("AotConsumer ok");
    return 0;
}

foreach (var difference in differences)
{
    Console.Error.WriteLine($"AotConsumer: {difference}");
}

return 1;

async Task ExpectAsync(string what, string path, System.Net.HttpStatusCode expectedStatus, string? expectedBody)
{
    using var response = await client.GetAsync(path);
    if (response.StatusCode != expectedStatus)
    {
        differences.Add($"{what}: expected status {(int)expectedStatus}, got {(int)response.StatusCode}");
    }

    if (expectedBody is not null)
    {
        var body = await response.Content.ReadAsStringAsync();
        if (body != expectedBody)
        {
            differences.Add($"{what}: expected body '{expectedBody}', got '{body}'");
        }
    }
}
