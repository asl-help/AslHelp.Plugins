using AslHelp.Plugins.Errors;
using NUnit.Framework;
using System.ComponentModel;
using System.Globalization;
using System.Threading;

namespace AslHelp.Plugins.Tests.Errors;

public sealed class GameErrorTests
{
    private static string AccessDenied => new Win32Exception(5).Message;

    // The memory ends its message with the reason of Windows, so access denied gets the hint to run LiveSplit as admin.
    [Test]
    public void NotOpened_ACauseThatEndsWithAccessDenied_AddsTheAdminHint()
    {
        var error = GameError.NotOpened(new FakeError($"Couldn't open process 42: {AccessDenied}"));

        Assert.That(
            error.Message,
            Is.EqualTo($"Couldn't open process 42: {AccessDenied.TrimEnd('.')}. A game that runs as admin needs LiveSplit to run as admin too."));
    }

    // Only the end of the message counts, so access denied in the middle or any other reason passes through as it is.
    [TestCase(87)]
    [TestCase(6)]
    [TestCase(0)]
    public void NotOpened_ACauseWithAnotherReason_KeepsTheMessage(int code)
    {
        string message = $"Couldn't open process 42: {new Win32Exception(code).Message}";

        Assert.That(GameError.NotOpened(new FakeError(message)).Message, Is.EqualTo(message));
    }

    // A reason after access denied or a message in another case isn't the message of Windows for access denied.
    [Test]
    public void NotOpened_AccessDeniedFollowedByMoreTextOrInAnotherCase_KeepsTheMessage()
    {
        string followed = $"{AccessDenied} Try later.";
        string upper = AccessDenied.ToUpperInvariant();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(GameError.NotOpened(new FakeError(followed)).Message, Is.EqualTo(followed));
            Assert.That(GameError.NotOpened(new FakeError(upper)).Message, Is.EqualTo(upper));
            Assert.That(GameError.NotOpened(new FakeError("")).Message, Is.Empty);
        }
    }

    // Windows formats the reason in the language of the user for both the memory and the plugin, whatever the culture of the thread.
    [Test]
    public void NotOpened_UnderAGermanCulture_StillAddsTheAdminHint()
    {
        var culture = Thread.CurrentThread.CurrentUICulture;
        string reason;
        try
        {
            Thread.CurrentThread.CurrentUICulture = CultureInfo.GetCultureInfo("de-DE");
            reason = new Win32Exception(5).Message;
        }
        finally
        {
            Thread.CurrentThread.CurrentUICulture = culture;
        }

        Assert.That(GameError.NotOpened(new FakeError("Couldn't open process 42: " + reason)).Message, Does.EndWith("run as admin too."));
    }
}
