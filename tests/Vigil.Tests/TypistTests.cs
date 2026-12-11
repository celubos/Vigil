using System.Runtime.InteropServices;
using Vigil.Core;
using Xunit;

namespace Vigil.Tests;

public class TypistTests
{
    private const uint Shift = 0xA0, RightShift = 0xA1, Ctrl = 0xA2, Alt = 0xA4, Caps = 0x14;
    private readonly nint us = LoadKeyboardLayoutW("00000409", 0x80);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint LoadKeyboardLayoutW(string id, uint flags);

    private Typist New() => new(us);

    private static char? Press(Typist t, char key) => t.Character(char.ToUpperInvariant(key), 0);

    [Fact]
    public void Letters_follow_Shift_and_Caps_Lock()
    {
        var t = New();
        Assert.Equal('a', Press(t, 'a'));
        t.Modifier(Shift, true);
        Assert.Equal('A', Press(t, 'a'));
        t.Modifier(Caps, true); t.Modifier(Caps, false);
        Assert.True(t.Caps);
        Assert.Equal('a', Press(t, 'a'));
        t.Modifier(Shift, false);
        Assert.Equal('A', Press(t, 'a'));
        t.Modifier(Caps, true); t.Modifier(Caps, false);
        Assert.Equal('a', Press(t, 'a'));
    }

    [Fact]
    public void Either_Shift_works_and_letting_one_go_keeps_the_other()
    {
        var t = New();
        t.Modifier(Shift, true);
        t.Modifier(RightShift, true);
        t.Modifier(Shift, false);
        Assert.Equal('!', t.Character('1', 0));
        t.Modifier(RightShift, false);
        Assert.Equal('1', t.Character('1', 0));
    }

    [Fact]
    public void Holding_Caps_Lock_toggles_it_once()
    {
        var t = New();
        bool before = t.Caps;
        for (int i = 0; i < 5; i++) t.Modifier(Caps, true);
        t.Modifier(Caps, false);
        Assert.NotEqual(before, t.Caps);
    }

    [Fact]
    public void Digits_space_and_symbols()
    {
        var t = New();
        Assert.Equal('7', t.Character('7', 0));
        Assert.Equal('7', t.Character(0x67, 0));
        Assert.Equal(' ', t.Character(0x20, 0));
        Assert.Equal('-', t.Character(0xBD, 0));
        Assert.Null(t.Character(0x70, 0));
        Assert.Null(t.Character(0x09, 0));
    }

    [Fact]
    public void Shortcuts_type_nothing()
    {
        var t = New();
        t.Modifier(Ctrl, true);
        Assert.Null(Press(t, 'a'));
        t.Modifier(Ctrl, false);
        t.Modifier(Alt, true);
        Assert.Null(Press(t, 'a'));
        t.Modifier(Alt, false);
        Assert.Equal('a', Press(t, 'a'));
    }

    [Fact]
    public void Characters_sent_as_Unicode_count() => Assert.Equal('é', New().Character(0xE7, 'é'));

    [Theory]
    [InlineData("correct horse battery 42!", true), InlineData("""~`@#$%^&*()_+{}|:"<>?[]\;',./""", true)]
    [InlineData("naïve", false), InlineData("пароль", false)]
    public void Only_what_one_key_press_types_can_be_in_a_password(string text, bool can) => Assert.Equal(can, Typist.CanType(text, us));

    [Fact]
    public void Every_password_that_can_be_set_can_be_typed()
    {
        for (char c = ' '; c <= '~'; c++)
        {
            Assert.True(Typist.CanType(c.ToString(), us));
            short key = VkKeyScanExW(c, us);
            var t = New();
            if ((key & 0x100) != 0) t.Modifier(Shift, true);
            Assert.Equal(c, t.Character((uint)(key & 0xFF), 0));
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern short VkKeyScanExW(char c, nint layout);
}
