# Resilient REST Sync for Unity

A Unity shop with **optimistic UI updates**. Players can buy several items in quick succession and see their gold and inventory change immediately. If a purchase fails after all retries, the client rolls back just that purchase and continues with the queue.

The client uses **UnityWebRequest** and **UniTask**. A local **ASP.NET Core** server simulates slow responses, HTTP 500 errors, and short-lived access tokens.

![Unity shop demo showing three sword purchases, retries in the Console, and a rollback from 700 to 800 gold](docs/shop-demo.gif)

**Watch the balance at the end.** Three clicks take it from 1,000 to 700 gold. When one purchase fails, the balance returns to 800. The two swords still on screen represent one confirmed purchase and one pending request.

## Quick start

Install Unity **6000.7.0f1** and the **.NET 11 SDK**. Make sure **Git** is on your PATH so Unity can fetch UniTask.

1. Clone the repository and open a terminal in its root folder. Start the mock server and leave the terminal open.

   ```sh
   dotnet run --project MockServer/GameServerMock/GameServerMock.csproj --no-launch-profile
   ```

2. Open [localhost:5000](http://localhost:5000/) in a browser. You should see **Server OK** and the current player state.
3. In Unity Hub, open the `UnityClient` folder. Wait for the packages to finish importing, then open [SampleScene](UnityClient/Assets/Scenes/SampleScene.unity) under `Assets/Scenes`.
4. Press **Play**. The client logs in automatically. When **Player state loaded** appears, click **Buy for 100 gold**.

> **Seeing HTTP 500 in the Console?** The server deliberately delays player and shop requests by 0.5–1.5 seconds. Each attempt has a 50% chance of failure. If the initial load fails, click **Retry**.

## Try it

| Action | What to watch |
| --- | --- |
| Click **Buy** three times quickly. | **Pending** counts purchases awaiting confirmation. **Revision** advances as the server confirms them. Refresh the browser page to compare the server balance with the shop. |
| Wait 20 seconds after login, then buy again. | Once the server rejects the expired token with HTTP 401, the client refreshes it and resends the request. Look for `Access token refreshed` in the Console. |
| Spend all available gold. | The button becomes unavailable immediately, even while purchases are pending. A rollback makes the refunded gold available again. |

**Start over.** Stop Play mode, restart the server with the command above, and press **Play** again. The server keeps a single player in memory. Sending `POST /debug/reset` between runs also resets the player and clears cached purchases.

**Adjust the simulation.** Set `Error500Chance` to `0` in [Program.cs](MockServer/GameServerMock/Program.cs) and restart the server to try the shop without simulated errors. On the Unity side, select **AppBootstrapper** in the Hierarchy to change the base URL, timeout (5 seconds), or retry limit (3 retries).

## How synchronization works

The shop calculates the visible balance and inventory from the **last confirmed server snapshot plus all pending purchases**. When the server confirms a purchase, the client removes it from the queue before applying the snapshot. That way, each sword appears exactly once.

| Component | Responsibility |
| --- | --- |
| [PlayerStateModel](UnityClient/Assets/Scripts/Application/PlayerStateModel.cs) | Stores the snapshot and queue. Ignores duplicate or older revisions. If a revision skips ahead, it accepts the new snapshot and clears pending purchases. |
| [ShopService](UnityClient/Assets/Scripts/Application/ShopService.cs) | Loads the player, assigns each purchase a unique `Idempotency-Key`, and sends purchases one at a time in click order. |
| [ApiClient](UnityClient/Assets/Scripts/Network/Client/ApiClient.cs) | Reuses the same key on retries, refreshes expired tokens, and retries timeouts and 5xx responses with exponential backoff and jitter. |
| [AppBootstrapper](UnityClient/Assets/Scripts/Bootstrap/AppBootstrapper.cs) | Creates the client, model, and service in `Awake` and connects them to the view. |
| [ShopView](UnityClient/Assets/Scripts/UI/ShopView.cs) | Forwards button clicks to the service and displays balance, inventory, pending purchases, and status messages. |

The mock server caches successful purchase responses by key. If the same request arrives again, the server can return the cached snapshot without charging the player twice.

## Tests

In Unity, open **Window → General → Test Runner → EditMode** and click **Run All**. The [six NUnit tests](UnityClient/Assets/Tests/EditMode/ShopServiceTests.cs) use a [fake API client](UnityClient/Assets/Tests/EditMode/FakeApiClient.cs), so the server can stay offline.

They cover purchase confirmation, rollback after HTTP 500, stale revisions, revision gaps, three rapid purchases with distinct keys, and overspending while a purchase is pending.
