namespace ZomboidManager.Tests;

public class PlayerActionCommandTests
{
    [Theory]
    [InlineData("admin")]
    [InlineData("moderator")]
    [InlineData("overseer")]
    [InlineData("gm")]
    [InlineData("observer")]
    [InlineData("none")]
    public void SetAccess_AcceptsEveryKnownLevel(string level)
    {
        string command = PlayerActionCommand.Build(new PlayerActionRequest
        {
            Action = "setaccess",
            Player = "Alice",
            Level = level
        });

        Assert.Equal($"setaccesslevel \"Alice\" {level}", command);
    }

    [Theory]
    [InlineData("")]
    [InlineData("superadmin")]
    [InlineData("admin; quit")]
    public void SetAccess_RejectsUnknownLevel(string level)
    {
        string command = PlayerActionCommand.Build(new PlayerActionRequest
        {
            Action = "setaccess",
            Player = "Alice",
            Level = level
        });

        Assert.Equal(string.Empty, command);
    }

    [Fact]
    public void QuotesInFreeTextCannotBreakOutOfTheArgument()
    {
        string command = PlayerActionCommand.Build(new PlayerActionRequest
        {
            Action = "kick",
            Player = "Al\"ice",
            Reason = "spam\" -ip \"x\r\n"
        });

        Assert.Equal("kickuser \"Alice\" -r \"spam -ip x\"", command);
    }

    [Fact]
    public void Ban_SendsOnlyTheArgumentsTheGameDefines()
    {
        Assert.Equal("banuser \"Alice\"", PlayerActionCommand.Build(new PlayerActionRequest
        {
            Action = "ban",
            Player = "Alice"
        }));
        Assert.Equal("banuser \"Alice\" -r \"griefing\"", PlayerActionCommand.Build(new PlayerActionRequest
        {
            Action = "ban",
            Player = "Alice",
            Reason = "griefing"
        }));
    }

    [Fact]
    public void AddXp_UsesPerkEqualsAmountSyntax()
    {
        string command = PlayerActionCommand.Build(new PlayerActionRequest
        {
            Action = "addxp",
            Player = "Alice",
            Skill = "Woodwork",
            XpAmount = "50"
        });

        Assert.Equal("addxp \"Alice\" Woodwork=50", command);
    }

    [Fact]
    public void AddXp_AcceptsLegacyPerksPrefix()
    {
        string command = PlayerActionCommand.Build(new PlayerActionRequest
        {
            Action = "addxp",
            Player = "Alice",
            Skill = "Perks.Strength",
            XpAmount = "10"
        });

        Assert.Equal("addxp \"Alice\" Strength=10", command);
    }

    [Theory]
    [InlineData("Woodwork", "0")]
    [InlineData("Woodwork", "-5")]
    [InlineData("Woodwork", "abc")]
    [InlineData("Wood work", "5")]
    [InlineData("", "5")]
    public void AddXp_RejectsInvalidSkillOrAmount(string skill, string amount)
    {
        string command = PlayerActionCommand.Build(new PlayerActionRequest
        {
            Action = "addxp",
            Player = "Alice",
            Skill = skill,
            XpAmount = amount
        });

        Assert.Equal(string.Empty, command);
    }

    [Theory]
    [InlineData("", "additem \"Alice\" \"Base.Axe\" 1")]
    [InlineData("3", "additem \"Alice\" \"Base.Axe\" 3")]
    [InlineData("zero", "")]
    [InlineData("0", "")]
    [InlineData("2.5", "")]
    public void AddItem_EmptyQuantityMeansOneAndInvalidQuantityIsRejected(string quantity, string expected)
    {
        Assert.Equal(expected, PlayerActionCommand.Build(new PlayerActionRequest
        {
            Action = "additem",
            Player = "Alice",
            ItemId = "Base.Axe",
            Quantity = quantity
        }));
    }

    [Fact]
    public void AddItem_RejectsBadItemIds()
    {
        Assert.Equal(string.Empty, PlayerActionCommand.Build(new PlayerActionRequest
        {
            Action = "additem",
            Player = "Alice",
            ItemId = "Base.Axe\" 999"
        }));
    }

    [Theory]
    [InlineData("banid", "76561198000000001", "banid 76561198000000001")]
    [InlineData("unbanid", "76561198000000001", "unbanid 76561198000000001")]
    [InlineData("banid", "7656", "")]
    [InlineData("unbanid", "76561198000000001; quit", "")]
    [InlineData("banid", "٧٦٥٦١١٩٨٠٠٠٠٠٠٠٠١", "")]
    public void SteamIdActions_RequireA17DigitId(string action, string steamId, string expected)
    {
        Assert.Equal(expected, PlayerActionCommand.Build(new PlayerActionRequest
        {
            Action = action,
            SteamId = steamId
        }));
    }

    [Fact]
    public void Godmode_FallsBackToTrueForUnknownFlags()
    {
        Assert.Equal("godmodeplayer \"Alice\" -false", PlayerActionCommand.Build(new PlayerActionRequest
        {
            Action = "godmode",
            Player = "Alice",
            Flag = "-false"
        }));
        Assert.Equal("invisibleplayer \"Alice\" -true", PlayerActionCommand.Build(new PlayerActionRequest
        {
            Action = "invisible",
            Player = "Alice",
            Flag = "maybe"
        }));
    }

    [Fact]
    public void MaskSecrets_HidesTheWhitelistPassword()
    {
        string command = PlayerActionCommand.Build(new PlayerActionRequest
        {
            Action = "whitelist_add",
            Player = "Bob",
            Password = "hunter2"
        });

        Assert.Equal("adduser \"Bob\" \"hunter2\"", command);
        Assert.Equal("adduser \"Bob\" \"***\"", PlayerActionCommand.MaskSecrets(command));
        Assert.Equal("kickuser \"Bob\"", PlayerActionCommand.MaskSecrets("kickuser \"Bob\""));
    }

    [Theory]
    [InlineData("pa\"ss")]
    [InlineData("pa\r\nss")]
    public void WhitelistAdd_RefusesPasswordsThatWouldBeAltered(string password)
    {
        Assert.Equal(string.Empty, PlayerActionCommand.Build(new PlayerActionRequest
        {
            Action = "whitelist_add",
            Player = "Bob",
            Password = password
        }));
    }

    [Theory]
    [InlineData("setaccess", true)]
    [InlineData("SetAccess", true)]
    [InlineData("banid", true)]
    [InlineData("unbanid", true)]
    [InlineData("godmode", false)]
    [InlineData("servermsg", false)]
    public void RefreshesPlayerData_CoversActionsThatChangeAccounts(string action, bool expected)
    {
        Assert.Equal(expected, PlayerActionCommand.RefreshesPlayerData(action));
    }

    [Fact]
    public void UnknownActionOrMissingPlayer_BuildsNothing()
    {
        Assert.Equal(string.Empty, PlayerActionCommand.Build(new PlayerActionRequest { Action = "explode", Player = "Alice" }));
        Assert.Equal(string.Empty, PlayerActionCommand.Build(new PlayerActionRequest { Action = "kick", Player = " \" " }));
    }

    [Fact]
    public void Warn_IsShownInTheChat_AndNeedsAReason()
    {
        var warning = new PlayerActionRequest
        {
            Action = "warn",
            Player = "Anna",
            Reason = "Spam",
            Message = "Warning for Anna: Spam"
        };

        Assert.Equal("servermsg \"Warning for Anna: Spam\"", PlayerActionCommand.Build(warning));
        Assert.Equal("", PlayerActionCommand.Build(warning with { Reason = " " }));
        Assert.Equal("", PlayerActionCommand.Build(warning with { Player = "" }));
    }

    [Fact]
    public void BanMinutes_DoNotChangeTheServerCommand()
    {
        var ban = new PlayerActionRequest { Action = "ban", Player = "Anna", Reason = "Spam", BanMinutes = 60 };
        Assert.Equal("banuser \"Anna\" -r \"Spam\"", PlayerActionCommand.Build(ban));
    }

    [Theory]
    [InlineData("User Anna doesn't exist.", true)]
    [InlineData("User Anna kicked.", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void UnknownPlayer_IsRecognizedInTheAnswer(string? response, bool unknown) =>
        Assert.Equal(unknown, PlayerActionCommand.IsUnknownPlayer(response));
}
