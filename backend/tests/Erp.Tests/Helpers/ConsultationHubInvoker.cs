using System.Security.Claims;
using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Hubs;
using Erp.Modules.Consultations.Services;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;

namespace Erp.Tests.Helpers;

// Runs ConsultationHub methods in-process with a given caller, so hub authorization rules are testable without a SignalR client.
public static class ConsultationHubInvoker
{
    public static async Task SendMessageAsync(IServiceProvider services, ClaimsPrincipal caller, Guid chatRoomId, string? content, string? attachmentUrl = null)
    {
        using var scope = services.CreateScope();
        var hub = new ConsultationHub(
            scope.ServiceProvider.GetRequiredService<ConsultationsDbContext>(),
            scope.ServiceProvider.GetRequiredService<ChatService>())
        {
            Context = new FakeCallerContext(caller),
            Clients = new FakeCallerClients(),
            Groups = new FakeGroupManager()
        };

        await hub.SendMessage(chatRoomId, content, attachmentUrl is null ? "Text" : "File", attachmentUrl);
    }

    public static ClaimsPrincipal Patient(Guid userId, Guid patientId)
        => Principal(userId, "Patient", new Claim("patient_id", patientId.ToString()));

    public static ClaimsPrincipal Consultant(Guid userId)
        => Principal(userId, "Consultant");

    private static ClaimsPrincipal Principal(Guid userId, string role, params Claim[] extra)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new(ClaimTypes.Role, role)
        };
        claims.AddRange(extra);
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "Test"));
    }

    public sealed class FakeCallerContext(ClaimsPrincipal user) : HubCallerContext
    {
        public bool Aborted { get; private set; }
        public override string ConnectionId { get; } = Guid.NewGuid().ToString("N");
        public override string? UserIdentifier => User?.FindFirstValue(ClaimTypes.NameIdentifier);
        public override ClaimsPrincipal? User { get; } = user;
        public override IDictionary<object, object?> Items { get; } = new Dictionary<object, object?>();
        public override IFeatureCollection Features { get; } = new FeatureCollection();
        public override CancellationToken ConnectionAborted => CancellationToken.None;
        public override void Abort() => Aborted = true;
    }

    private sealed class NoOpProxy : ISingleClientProxy
    {
        public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<T> InvokeCoreAsync<T>(string method, object?[] args, CancellationToken cancellationToken = default)
            => Task.FromResult(default(T)!);
    }

    private sealed class FakeCallerClients : IHubCallerClients
    {
        private static readonly NoOpProxy Proxy = new();

        public ISingleClientProxy Caller => Proxy;
        public IClientProxy Others => Proxy;
        public IClientProxy All => Proxy;
        IClientProxy IHubCallerClients<IClientProxy>.Caller => Proxy;
        public IClientProxy OthersInGroup(string groupName) => Proxy;
        public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => Proxy;
        public ISingleClientProxy Client(string connectionId) => Proxy;
        IClientProxy IHubClients<IClientProxy>.Client(string connectionId) => Proxy;
        public IClientProxy Clients(IReadOnlyList<string> connectionIds) => Proxy;
        public IClientProxy Group(string groupName) => Proxy;
        public IClientProxy Groups(IReadOnlyList<string> groupNames) => Proxy;
        public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => Proxy;
        public IClientProxy User(string userId) => Proxy;
        public IClientProxy Users(IReadOnlyList<string> userIds) => Proxy;
    }

    private sealed class FakeGroupManager : IGroupManager
    {
        public Task AddToGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task RemoveFromGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
