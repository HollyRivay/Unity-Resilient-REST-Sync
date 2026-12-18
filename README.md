**English** | [Русский](README.ru.md)

# Resilient REST Sync for Unity

This Unity shop uses **optimistic updates**. Your gold and inventory change as soon as you click **Buy**. The client sends purchases one at a time. If one fails after all retries, only that purchase rolls back.

Built with **C#**, **UnityWebRequest**, **UniTask**, and a local **ASP.NET Core** mock server.

![Three sword purchases and a rollback after an HTTP 500 error](docs/shop-demo.gif)

In the demo, three clicks take the balance from 1,000 to 700 gold. One purchase fails, bringing the balance back to 800. One sword is confirmed and one is still pending.

## Quick start

You'll need Unity **6000.7.0f1**, the **.NET 11 SDK**, and **Git** on your PATH so Unity can download UniTask.

### 1. Start the server

In **JetBrains Rider**, open [MockServer/GameServerMock.slnx](MockServer/GameServerMock.slnx), select **GameServerMock**, and click **Run**.

Alternatively, run this command from the repository root.

```sh
dotnet run --project MockServer/GameServerMock/GameServerMock.csproj --no-launch-profile
```

Leave the server running. Open [localhost:5000](http://localhost:5000/) to see **Server OK** and the player's balance. Use port `5000` even if Rider opens a different address.

### 2. Open the shop

1. Open the `UnityClient` folder in Unity Hub and wait for the packages to load.
2. Open [Assets/Scenes/SampleScene.unity](UnityClient/Assets/Scenes/SampleScene.unity) and press **Play**.
3. The client logs in automatically. Wait for **Player state loaded**, then click **Buy for 100 gold**.

> **HTTP 500 errors are intentional.** The server delays player and shop requests by 0.5–1.5 seconds. Each attempt has a 50% chance of failure. If the initial load fails, click **Retry**.

## Try it

- **Click Buy three times quickly.** Watch **Pending** count down and **Revision** increase as the server confirms purchases. Refresh the browser page to compare balances.
- **Wait 20 seconds after login, then buy again.** After HTTP 401, the client refreshes the expired token and retries the request. Look for `Access token refreshed` in the Unity Console.
- **Spend all your gold.** The **Buy** button becomes unavailable before the server replies. If a purchase rolls back, you can spend the gold again.

**Reset the shop.** The server stores one player in memory. Exit Play mode, restart the server or send `POST /debug/reset`, then press **Play** again.

**Change the settings.** To disable simulated errors, set `Error500Chance = 0` in [Program.cs](MockServer/GameServerMock/Program.cs) and restart the server. In Unity, select **AppBootstrapper** to edit the server URL, timeout (5 seconds), and retry limit (3) in the Inspector.

## How it works

The shop shows the last confirmed server state plus pending purchases. Each purchase gets a unique `Idempotency-Key`. Retries use the same key so the server can return a cached result without charging twice.

| Component | Role |
| --- | --- |
| [PlayerStateModel](UnityClient/Assets/Scripts/Application/PlayerStateModel.cs) | Recalculates gold and inventory. Ignores old or duplicate revisions. If a revision skips ahead, it adopts the server state and clears the queue. |
| [ShopService](UnityClient/Assets/Scripts/Application/ShopService.cs) | Logs in, loads player data, and processes purchases in click order. |
| [ApiClient](UnityClient/Assets/Scripts/Network/Client/ApiClient.cs) | Refreshes tokens and retries requests after timeouts or HTTP 5xx errors. By default, it waits 1, 2, then 4 seconds between attempts, plus up to 300 ms of jitter. |
| [AppBootstrapper](UnityClient/Assets/Scripts/Bootstrap/AppBootstrapper.cs) | Connects the API client, model, service, and view when the scene starts. |
| [ShopView](UnityClient/Assets/Scripts/UI/ShopView.cs) | Handles clicks and displays the current state. |

## Tests

In Unity, open **Window → General → Test Runner → EditMode** and click **Run All**. The [six NUnit tests](UnityClient/Assets/Tests/EditMode/ShopServiceTests.cs) use [FakeApiClient](UnityClient/Assets/Tests/EditMode/FakeApiClient.cs) and run without the server.

They cover purchase confirmation, rollback after HTTP 500, stale revisions, revision gaps, three rapid purchases with distinct keys, and overspending while a purchase is pending.

## Development notes

I wrote the first version of the Unity client myself. I then used AI to help refactor the code, write unit tests, and improve the UI.

I used AI to generate all the code for the ASP.NET Core mock server. It simulates network delays and HTTP 500 errors so I can test how the client retries requests and rolls back failed purchases.
