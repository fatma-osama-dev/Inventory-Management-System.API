using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Inventory_Management_System.API.Hubs;

[Authorize]
public sealed class InventoryAlertsHub : Hub
{
}
