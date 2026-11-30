using System.Text.Json;
using Microsoft.AspNetCore.Http;
using PhoneBox.Agent;
using Xunit;

public sealed class HostPowerStateTests
{
    [Fact]
    public async Task AnOpenWaitIsReleasedBySuspendAndItsResponseCompletesTheSend()
    {
        var power = new HostPowerState();
        var initial = new DefaultHttpContext();
        initial.Response.Body = new MemoryStream();
        await power.ReplyAsync(null, initial);
        initial.Response.Body.Position = 0;
        var initialState = await JsonSerializer.DeserializeAsync<HostPowerState.Snapshot>(
            initial.Response.Body, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.NotNull(initialState);

        var waiting = new DefaultHttpContext();
        waiting.Response.Body = new MemoryStream();
        var response = power.ReplyAsync(initialState.Version, waiting);
        Assert.False(response.IsCompleted);

        var sent = power.Report(true);
        await Task.WhenAll(response, sent).WaitAsync(TimeSpan.FromSeconds(2));
        Assert.True(await sent);
        waiting.Response.Body.Position = 0;
        var sleeping = await JsonSerializer.DeserializeAsync<HostPowerState.Snapshot>(
            waiting.Response.Body, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.NotNull(sleeping);
        Assert.True(sleeping.Sleeping);
        Assert.True(sleeping.Version > initialState.Version);
    }
}
