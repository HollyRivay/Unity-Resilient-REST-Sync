using System.Collections.Concurrent;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

// ==========================================
// CHAOS SETTINGS (adjust for testing)
// ==========================================
var chaos = new ChaosConfig
{
    MinDelayMs = 500,      // Minimum delay in milliseconds
    MaxDelayMs = 1500,     // Maximum delay in milliseconds
    Error500Chance = 0.50  // Probability of returning HTTP 500 (Internal Server Error)
};

// ==========================================
// IN-MEMORY SERVER STATE
// ==========================================
var stateLock = new object();
var playerState = new PlayerState { Gold = 1000, Inventory = new List<string>(), Revision = 1 };

var shopCatalog = new Dictionary<string, int>
{
    ["potion"] = 50,
    ["sword"] = 100,
    ["shield"] = 150
};

// Authentication tokens and purchase results cached by idempotency key
string? currentAccessToken = null;
DateTime accessTokenExpiresAt = DateTime.MinValue;
string? currentRefreshToken = null;
var processedIdempotencyKeys = new ConcurrentDictionary<string, PlayerState>();

// ==========================================
// CHAOS MIDDLEWARE (simulated delays and HTTP 500 errors)
// ==========================================
app.Use(async (context, next) =>
{
    var path = context.Request.Path.Value ?? "";
    
    // Simulate delays and errors only on gameplay endpoints so debugging tools stay available.
    if (path.StartsWith("/player") || path.StartsWith("/shop"))
    {
        if (chaos.MaxDelayMs > 0)
        {
            var delay = Random.Shared.Next(chaos.MinDelayMs, chaos.MaxDelayMs + 1);
            await Task.Delay(delay);
        }

        if (Random.Shared.NextDouble() < chaos.Error500Chance)
        {
            Console.WriteLine($"[CHAOS] 500 Internal Server Error -> {path}");
            context.Response.StatusCode = 500;
            await context.Response.WriteAsJsonAsync(new { error = "Simulated server crash" });
            return;
        }
    }

    await next();
});

// Check that the bearer token matches the current access token and has not expired.
bool IsAuthorized(HttpContext ctx)
{
    var authHeader = ctx.Request.Headers.Authorization.ToString();
    if (string.IsNullOrEmpty(authHeader) || !authHeader.StartsWith("Bearer "))
        return false;

    var token = authHeader["Bearer ".Length..].Trim();
    return token == currentAccessToken && DateTime.UtcNow < accessTokenExpiresAt;
}

// ==========================================
// API ENDPOINTS
// ==========================================

// 1. Log in. The access token expires after 20 seconds to make token refresh easy to test.
app.MapPost("/auth/login", () =>
{
    currentAccessToken = $"acc_{Guid.NewGuid():N}";
    currentRefreshToken = $"ref_{Guid.NewGuid():N}";
    accessTokenExpiresAt = DateTime.UtcNow.AddSeconds(20);

    Console.WriteLine($"[AUTH] Login. AccessToken expires in 20s.");
    return Results.Ok(new AuthResponse(currentAccessToken, currentRefreshToken, 20));
});

// 2. Refresh the access token
app.MapPost("/auth/refresh", (RefreshRequest req) =>
{
    if (string.IsNullOrEmpty(req.RefreshToken) || req.RefreshToken != currentRefreshToken)
    {
        Console.WriteLine("[AUTH] Refresh failed: invalid token.");
        return Results.Unauthorized();
    }

    currentAccessToken = $"acc_{Guid.NewGuid():N}";
    currentRefreshToken = $"ref_{Guid.NewGuid():N}";
    accessTokenExpiresAt = DateTime.UtcNow.AddSeconds(20);

    Console.WriteLine("[AUTH] Token refreshed (+20s).");
    return Results.Ok(new AuthResponse(currentAccessToken, currentRefreshToken, 20));
});

// 3. Get the current player state
app.MapGet("/player/state", (HttpContext ctx) =>
{
    if (!IsAuthorized(ctx)) return Results.Unauthorized();

    lock (stateLock)
    {
        return Results.Ok(playerState.Clone());
    }
});

// 4. Buy an item with optional support for the Idempotency-Key header
app.MapPost("/shop/buy", (HttpContext ctx, BuyRequest req) =>
{
    if (!IsAuthorized(ctx)) return Results.Unauthorized();

    var idempotencyKey = ctx.Request.Headers["Idempotency-Key"].ToString();
    if (!string.IsNullOrEmpty(idempotencyKey) && processedIdempotencyKeys.TryGetValue(idempotencyKey, out var cachedState))
    {
        Console.WriteLine($"[SHOP] Duplicate request detected (Key: {idempotencyKey}). Returning cached state.");
        return Results.Ok(cachedState);
    }

    if (!shopCatalog.TryGetValue(req.ItemId, out var price))
        return Results.BadRequest(new { error = $"Unknown item: {req.ItemId}" });

    lock (stateLock)
    {
        if (playerState.Gold < price)
            return Results.BadRequest(new { error = "Not enough gold" });

        playerState.Gold -= price;
        playerState.Inventory.Add(req.ItemId);
        playerState.Revision++;

        var snapshot = playerState.Clone();

        if (!string.IsNullOrEmpty(idempotencyKey))
            processedIdempotencyKeys[idempotencyKey] = snapshot;

        Console.WriteLine($"[SHOP] Bought '{req.ItemId}'. Gold: {playerState.Gold}, Rev: {playerState.Revision}");
        return Results.Ok(snapshot);
    }
});

// 5. Reset the player state and clear cached purchases between tests without restarting the server.
app.MapPost("/debug/reset", () =>
{
    lock (stateLock)
    {
        playerState = new PlayerState { Gold = 1000, Inventory = new List<string>(), Revision = 1 };
        processedIdempotencyKeys.Clear();
    }
    Console.WriteLine("[DEBUG] State reset.");
    return Results.Ok(playerState);
});

// Display the server status page in a browser.
app.MapGet("/", () =>
{
    lock (stateLock)
    {
        var inv = playerState.Inventory.Count > 0 ? string.Join(", ", playerState.Inventory) : "пусто";
        var html = $"""
                    <!DOCTYPE html>
                    <html>
                    <head><meta charset="utf-8"><title>GameServerMock</title></head>
                    <body style="font-family: monospace; background: #1e1e1e; color: #d4d4d4; padding: 20px;">
                        <h2 style="color: #4ec9b0;">● Server OK</h2>
                        <p><b>Gold:</b> {playerState.Gold}</p>
                        <p><b>Revision:</b> {playerState.Revision}</p>
                        <p><b>Inventory:</b> {inv}</p>
                        <hr style="border-color: #333;">
                        <p><b>Chaos:</b> Delay {chaos.MinDelayMs}-{chaos.MaxDelayMs}ms | 500 Chance: {chaos.Error500Chance * 100}%</p>
                        <p><b>Auth Token Active:</b> {(DateTime.UtcNow < accessTokenExpiresAt ? "Yes" : "No")}</p>
                    </body>
                    </html>
                    """;
        return Results.Content(html, "text/html");
    }
});

app.Run("http://localhost:5000");

// ==========================================
// DATA MODELS
// ==========================================
record AuthResponse(string AccessToken, string RefreshToken, int ExpiresInSeconds);
record RefreshRequest(string RefreshToken);
record BuyRequest(string ItemId);

class ChaosConfig
{
    public int MinDelayMs { get; set; }
    public int MaxDelayMs { get; set; }
    public double Error500Chance { get; set; }
}

class PlayerState
{
    public int Gold { get; set; }
    public List<string> Inventory { get; set; } = new();
    public int Revision { get; set; }

    public PlayerState Clone() => new()
    {
        Gold = Gold,
        Inventory = new List<string>(Inventory),
        Revision = Revision
    };
}