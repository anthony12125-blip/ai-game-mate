// A local stdio peer for testing concurrent client requests without a sign-in.
using System.Text.Json;
using System.Text.Json.Nodes;

static void Send(object value) => Console.WriteLine(JsonSerializer.Serialize(value));
int threads = 0;
while (await Console.In.ReadLineAsync() is { } line)
{
    var request = JsonNode.Parse(line)!;
    if (request["id"] is not { } id) continue;
    var argsNode = request["params"]!;
    switch (request["method"]?.ToString())
    {
        case "thread/start":
            Send(new { id, result = new { thread = new { id = (++threads).ToString() } } });
            break;
        case "turn/start":
            var threadId = argsNode["threadId"]!.ToString();
            var input = argsNode["input"]!.AsArray();
            var delta = input.Last()!["text"]!.ToString();
            if (input.Count > 1 && (input[0]!["type"]?.ToString() != "image" || input[0]!["url"]?.ToString() != "data:image/jpeg;base64,AQID"))
                delta = "unexpected image input";
            Send(new { id, result = new { turn = new { id = threadId } } });
            await Task.Delay(60);
            Send(new { method = "item/agentMessage/delta", @params = new { threadId, delta } });
            await Task.Delay(30);
            Send(new { method = "turn/completed", @params = new { threadId, turn = new { status = "completed" } } });
            break;
        default:
            Send(new { id, result = new { } });
            break;
    }
}
