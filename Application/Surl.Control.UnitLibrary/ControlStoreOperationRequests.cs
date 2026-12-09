using System.Text.Json;
using Surl.HttpServing;
using Surl.Protocol.Abstractions;

namespace Surl.Control;

/// <summary>
/// Answers the two generic store routes (ADR-0200 decision 5, BL-2485): <c>GET /v1/stores</c> lists every store and
/// the operations it describes, and <c>POST /v1/stores/{store}/operations/{operation}</c> runs one. A store added
/// later is served by these routes without a new one.
/// </summary>
/// <param name="target">What the endpoint drives.</param>
/// <param name="answers">Writes the answers.</param>
internal sealed class ControlStoreOperationRequests(IControlTarget target, ControlAnswers answers)
{
    private const string ArgumentsMember = "arguments";

    /// <summary><c>GET /v1/stores</c>.</summary>
    /// <param name="request">The request.</param>
    /// <returns><c>{"stores":[{"store","operations":[{"name","kind","description","arguments":[...]}]}]}</c>.</returns>
    public Task<HttpAnswer> ListStoresAsync(ControlRequest request)
    {
        var body = WriteJson(json =>
        {
            json.WriteStartObject();
            json.WriteStartArray("stores");
            target.DescribeStores().ToList().ForEach(description => WriteStore(json, description));
            json.WriteEndArray();
            json.WriteEndObject();
        });

        return Task.FromResult(answers.Bytes(request.Http, "application/json", body, []));
    }

    /// <summary>
    /// <c>POST /v1/stores/{store}/operations/{operation}</c>: runs the operation with the body's <c>arguments</c>.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns><c>200 {"store","operation","kind","result"}</c>.</returns>
    /// <exception cref="ControlErrorException">
    /// <c>404</c> for an unknown or invalid store or an unknown operation; <c>400</c> for a body that is not
    /// <c>{"arguments":{...}}</c> or an argument that is unknown, missing or of the wrong type.
    /// </exception>
    public async Task<HttpAnswer> RunOperationAsync(ControlRequest request)
    {
        var (store, operation) = FindOperation(request.Parameters[0], request.Parameters[1]);
        var arguments = await ReadArgumentsAsync(request, operation);
        var body = await RunAsync(store, operation, arguments, request.CancellationToken);

        return answers.Bytes(request.Http, "application/json", body, []);
    }

    private static string Lower(Enum value) => value.ToString().ToLowerInvariant();

    private static void WriteStore(Utf8JsonWriter json, ControlStoreDescription description)
    {
        json.WriteStartObject();
        json.WriteString("store", description.Store.Text);
        json.WriteStartArray("operations");
        description.Operations.ToList().ForEach(operation => WriteOperation(json, operation));
        json.WriteEndArray();
        json.WriteEndObject();
    }

    private static void WriteOperation(Utf8JsonWriter json, StoreOperation operation)
    {
        json.WriteStartObject();
        json.WriteString("name", operation.Name);
        json.WriteString("kind", Lower(operation.Kind));
        json.WriteString("description", operation.Description);
        json.WriteStartArray("arguments");
        operation.Arguments.ToList().ForEach(argument => WriteArgument(json, argument));
        json.WriteEndArray();
        json.WriteEndObject();
    }

    private static void WriteArgument(Utf8JsonWriter json, StoreArgument argument)
    {
        json.WriteStartObject();
        json.WriteString("name", argument.Name);
        json.WriteString("type", Lower(argument.Type));
        json.WriteBoolean("required", argument.IsRequired);
        json.WriteString("description", argument.Description);
        json.WriteEndObject();
    }

    private static byte[] WriteJson(Action<Utf8JsonWriter> write)
    {
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer))
        {
            write(json);
        }

        return buffer.ToArray();
    }

    // The store and operation the path names; a name that is not a valid store name is simply not found.
    private (StoreName Store, StoreOperation Operation) FindOperation(string storeText, string operationName)
    {
        var description = StoreName.TryCreate(storeText, out var name)
            ? target.DescribeStores().FirstOrDefault(candidate => candidate.Store == name)
            : null;
        var operation = description?.Operations.FirstOrDefault(candidate => candidate.Name == operationName);

        return description is null
            ? throw new ControlErrorException(ControlError.NotFound($"no store named '{storeText}' has operations"))
            : (description.Store, operation ?? throw new ControlErrorException(ControlError.NotFound($"the store '{storeText}' has no operation '{operationName}'")));
    }

    private async Task<byte[]> RunAsync(StoreName store, StoreOperation operation, Dictionary<string, StoreArgumentValue> arguments, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        await using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteString("store", store.Text);
            json.WriteString("operation", operation.Name);
            json.WriteString("kind", Lower(operation.Kind));
            json.WriteStartObject("result");
            await target.RunStoreOperationAsync(store, operation.Name, arguments, new JsonStoreResultWriter(json), cancellationToken);
            json.WriteEndObject();
            json.WriteEndObject();
        }

        return buffer.ToArray();
    }

    // The body's arguments, typed as the operation declares them; no body means no arguments.
    private static async Task<Dictionary<string, StoreArgumentValue>> ReadArgumentsAsync(ControlRequest request, StoreOperation operation)
    {
        var body = await ControlRequestBody.ReadAsync(request.Http, request.CancellationToken);
        try
        {
            var arguments = body.Length == 0 ? [] : ReadArgumentMembers(request, body, operation);
            StoreArgumentValues.Check(operation, arguments);

            return arguments;
        }
        catch (StoreArgumentException refused)
        {
            throw new ControlErrorException(ControlError.BadRequest(refused.Message));
        }
    }

    private static Dictionary<string, StoreArgumentValue> ReadArgumentMembers(ControlRequest request, byte[] body, StoreOperation operation)
    {
        ControlRequestBody.RequireMediaType(request.Http, "application/json");
        try
        {
            using var document = JsonDocument.Parse(body);

            return ReadArgumentsObject(document.RootElement, operation);
        }
        catch (JsonException)
        {
            throw BadBody();
        }
    }

    private static Dictionary<string, StoreArgumentValue> ReadArgumentsObject(JsonElement root, StoreOperation operation)
    {
        var members = root.ValueKind == JsonValueKind.Object ? root.EnumerateObject().ToArray() : [];
        var isShaped = root.ValueKind == JsonValueKind.Object
            && members.All(member => member.Name == ArgumentsMember && member.Value.ValueKind == JsonValueKind.Object);

        return isShaped
            ? members.SelectMany(member => member.Value.EnumerateObject()).ToDictionary(member => member.Name, member => ReadValue(operation, member), StringComparer.Ordinal)
            : throw BadBody();
    }

    private static ControlErrorException BadBody() =>
        new(ControlError.BadRequest("the body must be a JSON object holding only an arguments object"));

    private static StoreArgumentValue ReadValue(StoreOperation operation, JsonProperty member)
    {
        var argument = operation.Arguments.FirstOrDefault(candidate => candidate.Name == member.Name)
            ?? throw new StoreArgumentException($"unknown argument '{member.Name}'");

        return TryRead(argument.Type, member.Value) ?? throw new StoreArgumentException($"argument '{argument.Name}' must be {Describe(argument.Type)}");
    }

    private static StoreArgumentValue? TryRead(StoreArgumentType type, JsonElement value) => (type, value.ValueKind) switch
    {
        (StoreArgumentType.Text, JsonValueKind.String) => StoreArgumentValue.Text(value.GetString()!),
        (StoreArgumentType.Integer, JsonValueKind.Number) when value.TryGetInt64(out var number) => StoreArgumentValue.Integer(number),
        (StoreArgumentType.Flag, JsonValueKind.True) => StoreArgumentValue.Flag(true),
        (StoreArgumentType.Flag, JsonValueKind.False) => StoreArgumentValue.Flag(false),
        (StoreArgumentType.Bytes, JsonValueKind.String) when value.TryGetBytesFromBase64(out var bytes) => StoreArgumentValue.Bytes(bytes),
        _ => null,
    };

    private static string Describe(StoreArgumentType type) => type switch
    {
        StoreArgumentType.Text => "a string",
        StoreArgumentType.Integer => "a whole number",
        StoreArgumentType.Flag => "true or false",
        _ => "a base64 string",
    };
}
