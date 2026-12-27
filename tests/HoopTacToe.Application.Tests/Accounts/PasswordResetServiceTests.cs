using HoopTacToe.Application.Abstractions.Identity;
using HoopTacToe.Application.Accounts;
using Microsoft.Extensions.Options;

namespace HoopTacToe.Application.Tests.Accounts;

public class PasswordResetServiceTests
{
    private readonly FakeAccountStore accounts = new();
    private readonly FakePasswordResetStore store = new();
    private readonly FakeEmailSender emails = new();
    private readonly FakeConnections connections = new();
    private readonly PasswordResetOptions options = new() { PublicUrl = "https://play.example/" };

    [Fact]
    public async Task Request_EmailsALinkWithTheConfiguredAddressAndTheLinkToken()
    {
        var user = accounts.Add("kaanbk");

        await Service().RequestAsync(" KAANBK@example.test ");

        var mail = Assert.Single(emails.Sent);
        Assert.Equal("kaanbk@example.test", mail.To);
        var link = $"https://play.example/#/reset-password/{user.Id}/{FakePasswordResetStore.Token(user.Id, PasswordResetStep.Link)}";
        Assert.Contains(link, mail.Text, StringComparison.Ordinal);
        Assert.Contains(link, mail.Html, StringComparison.Ordinal);
        Assert.Contains("5 minutes", mail.Text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    [InlineData("nobody@example.test")]
    [InlineData("inactive@example.test")]
    public async Task Request_WithoutAnActiveAccount_AnswersTheSameAndSendsNothing(string? email)
    {
        accounts.Add("inactive", active: false);
        accounts.Add("kaanbk");

        Assert.Equal(await Service().RequestAsync("kaanbk@example.test"), await Service().RequestAsync(email));
        Assert.Single(emails.Sent);
    }

    [Fact]
    public async Task Open_ExchangesTheLinkTokenForAFormToken()
    {
        var user = accounts.Add("kaanbk");

        var form = await Service().OpenAsync(user.Id, FakePasswordResetStore.Token(user.Id, PasswordResetStep.Link));

        Assert.Equal(new PasswordResetFormDto(FakePasswordResetStore.Token(user.Id, PasswordResetStep.Form), 300), form);
        Assert.Null(await Service().OpenAsync(user.Id, form!.Token)); // a form token does not open the form again
        Assert.Null(await Service().OpenAsync(user.Id, null));
    }

    [Fact]
    public async Task Reset_SavesThePasswordOnceAndEndsOpenConnections()
    {
        var user = accounts.Add("kaanbk");
        var request = new ResetPasswordRequest(user.Id, FakePasswordResetStore.Token(user.Id, PasswordResetStep.Form), "new-password", "new-password");

        Assert.True((await Service().ResetAsync(request)).Succeeded);
        Assert.Equal("new-password", store.Passwords[user.Id]);
        Assert.Equal([user.Id], connections.Disconnected);

        Assert.True((await Service().ResetAsync(request)).LinkExpired);
        Assert.Single(connections.Disconnected);
    }

    [Theory]
    [InlineData("short", "short", AccountField.Password)]
    [InlineData("new-password", "other-password", AccountField.ConfirmPassword)]
    public async Task Reset_ChecksThePasswordLikeRegistration(string password, string confirm, AccountField field)
    {
        var user = accounts.Add("kaanbk");

        var result = await Service().ResetAsync(new ResetPasswordRequest(user.Id, FakePasswordResetStore.Token(user.Id, PasswordResetStep.Form), password, confirm));

        Assert.Equal((false, false), (result.Succeeded, result.LinkExpired));
        Assert.Equal(field, Assert.Single(result.Errors).Field);
        Assert.Empty(store.Passwords); // and the form can be sent again
        Assert.DoesNotContain(user.Id, store.Used);
    }

    [Theory]
    [InlineData("http://play.example", 300, 1)] // the link must not travel unencrypted
    [InlineData("play.example", 300, 1)]
    [InlineData("https://play.example", 0, 1)]
    [InlineData("https://play.example", 300, 0)]
    public void Options_AreValidated(string url, int seconds, int errors) =>
        Assert.Equal(errors, new PasswordResetOptions { PublicUrl = url, LinkSeconds = seconds }.Validate().Count());

    private PasswordResetService Service() =>
        new(accounts, store, emails, connections, Options.Create(options), AccountFixtures.Options());
}
