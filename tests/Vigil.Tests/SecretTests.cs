using System.Text;
using Vigil.Core;
using Xunit;

namespace Vigil.Tests;

public class SecretTests
{
    [Theory]
    [InlineData("246810", true), InlineData("90210734", true)]
    [InlineData("12345", false), InlineData("", false), InlineData("123456", false), InlineData("987654", false)]
    [InlineData("777777", false), InlineData("12a456", false), InlineData("١٢٣٤٥٦", false)]
    [InlineData("123456789012345678901234567890123", false)]
    public void PINs(string pin, bool fine) => Assert.Equal(fine, SettingsRules.Problem(CredentialKind.Pin, pin) is null);

    [Theory]
    [InlineData("correct horse", true), InlineData("Tr0ub4dor&3", true), InlineData("12345678", true)]
    [InlineData("short", false), InlineData(" leading space", false), InlineData("trailing ", false), InlineData("aaaaaaaa", false)]
    [InlineData("tab\there!", false), InlineData("emoji 😀😀😀", false), InlineData("日本語のパスワード", false)]
    public void Passwords(string password, bool fine) => Assert.Equal(fine, SettingsRules.Problem(CredentialKind.Password, password) is null);

    [Theory]
    [InlineData(false, "246810"), InlineData(true, "correct horse")]
    public void The_right_one_opens_and_only_the_right_one(bool word, string secret)
    {
        var kind = word ? CredentialKind.Password : CredentialKind.Pin;
        var c = new VigilConfig();
        ConfigStore.SetSecret(c, kind, secret);
        Assert.Equal(kind, c.Credential);
        Assert.Equal(kind == CredentialKind.Password, c.Keyboard is not null);
        Assert.True(ConfigStore.PinReadable(c));
        Assert.Equal(PinCheck.Correct, ConfigStore.CheckPin(c, secret));
        foreach (string wrong in new[] { "", secret + "1", secret[..^1], secret.ToUpperInvariant() + "x", "000000" })
            Assert.Equal(PinCheck.Wrong, ConfigStore.CheckPin(c, wrong));
    }

    [Fact]
    public void A_second_one_has_to_be_different()
    {
        var c = new VigilConfig();
        ConfigStore.SetSecret(c, CredentialKind.Pin, "246810");
        Assert.Equal(6, c.SecretLength);
        Assert.False(ConfigStore.SetSecond(c, "246810"));
        Assert.Null(c.SecondPin);
        Assert.True(ConfigStore.SetSecond(c, "135799"));
        Assert.Equal(PinCheck.Correct, ConfigStore.CheckRecord(c.SecondPin!, "135799"));
        ConfigStore.SetSecret(c, CredentialKind.Pin, "864200");
        Assert.NotNull(c.SecondPin);
        ConfigStore.SetSecret(c, CredentialKind.Password, "Correct horse 9!");
        Assert.Null(c.SecondPin);
        Assert.Equal(0, c.SecretLength);
        Assert.True(ConfigStore.SetSecond(c, null));
    }

    [Fact]
    public void A_PIN_unlocks_without_Enter_only_if_nothing_would_be_cut_off()
    {
        var c = new VigilConfig { AutoUnlock = true };
        Assert.Equal(0, c.UnlocksAt);
        ConfigStore.SetSecret(c, CredentialKind.Pin, "24681012");
        Assert.Equal(8, c.UnlocksAt);
        ConfigStore.SetSecond(c, "135799");
        Assert.Equal(8, c.UnlocksAt);
        ConfigStore.SetSecond(c, "1357991357");
        Assert.Equal(0, c.UnlocksAt);
        ConfigStore.SetSecond(c, null);
        Assert.Equal(8, c.UnlocksAt);
        c.AutoUnlock = false;
        Assert.Equal(0, c.UnlocksAt);
    }

    [Fact]
    public void A_password_minds_capitals()
    {
        var record = ConfigStore.HashPin("Correct horse");
        Assert.Equal(PinCheck.Wrong, ConfigStore.CheckRecord(record, "correct horse"));
    }

    [Fact]
    public void Nothing_readable_is_saved()
    {
        if (!Setup.Scratch) return;
        var c = new VigilConfig();
        ConfigStore.SetSecret(c, CredentialKind.Password, "plainly visible");
        ConfigStore.WriteAlertUrl(c, "https://example.com/hook/secret-part");
        ConfigStore.Save(c);
        string file = File.ReadAllText(Paths.ConfigFile);
        foreach (string secret in new[] { "plainly visible", "secret-part" })
        {
            Assert.DoesNotContain(secret, file);
            Assert.DoesNotContain(Convert.ToBase64String(Encoding.UTF8.GetBytes(secret))[..12], file);
        }
        Assert.True(c.Pin!.Sealed);
        Assert.Equal("https://example.com/hook/secret-part", ConfigStore.ReadAlertUrl(ConfigStore.Load()));
    }

    [Fact]
    public void Two_hashes_of_one_PIN_differ() => Assert.NotEqual(ConfigStore.HashPin("246810").Salt, ConfigStore.HashPin("246810").Salt);

    [Fact]
    public void A_damaged_record_is_never_a_wrong_PIN()
    {
        foreach (var damage in new Action<PinRecord>[]
        {
            r => r.Hash = r.Hash[..^8] + "AAAAAAA=", r => r.Hash = "not base64!", r => r.Hash = "", r => r.Iterations = 0,
        })
        {
            var c = new VigilConfig();
            ConfigStore.SetSecret(c, CredentialKind.Pin, "246810");
            damage(c.Pin!);
            Assert.False(ConfigStore.PinReadable(c));
            Assert.Equal(PinCheck.Unavailable, ConfigStore.CheckPin(c, "246810"));
        }
    }
}
