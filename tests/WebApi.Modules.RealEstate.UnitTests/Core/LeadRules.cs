using soft.square.net.WebApi.Modules.RealEstate.Core.LeadAggregate;

namespace soft.square.net.WebApi.Modules.RealEstate.UnitTests.Core;

/// <summary>A lead is personal data: what it must carry, what it refuses, how it expires.</summary>
public sealed class LeadRules
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 9, 0, 0, TimeSpan.Zero);

    private static LeadInput Input(string name = "منى أحمد", string? phone = "+20 100 123 4567", string? email = null, string? message = "هل ما زالت الشقة متاحة؟", string consent = "أوافق") =>
        new(name, phone, email, message, consent, "ar");

    [Fact]
    public void ALeadKeepsTheConsentTextItsTimeAndItsExpiry()
    {
        var lead = Lead.Create(7, "agent-1", Input(), Now, 24);

        lead.ListingId.ShouldBe(7);
        lead.AgentKey.ShouldBe("agent-1");
        lead.Status.ShouldBe(LeadStatus.New);
        lead.ConsentText.ShouldBe("أوافق");
        lead.ConsentAt.ShouldBe(Now);
        lead.ExpiresAt.ShouldBe(Now.AddMonths(24));
        lead.Phone.ShouldBe("+201001234567");
    }

    [Theory]
    [InlineData("٠١٠٠١٢٣٤٥٦٧", "01001234567")]
    [InlineData("(010) 0123-4567", "01001234567")]
    [InlineData("+٢٠١٠٠١٢٣٤٥٦٧", "+201001234567")]
    public void PhonesAreReadWithArabicDigitsAndSeparators(string typed, string stored) => Lead.NormalizePhone(typed).ShouldBe(stored);

    [Theory]
    [InlineData("12345")]
    [InlineData("0100abc4567")]
    [InlineData("1234567890123456")]
    public void BadPhonesAreRefused(string typed) => Should.Throw<DomainException>(() => Lead.NormalizePhone(typed));

    [Fact]
    public void ANameAndAWayToAnswerAreRequired()
    {
        Should.Throw<DomainException>(() => Lead.Create(1, "a", Input(name: " "), Now, 24));
        Should.Throw<DomainException>(() => Lead.Create(1, "a", Input(phone: null, email: null), Now, 24));
        Lead.Create(1, "a", Input(phone: null, email: "mona@example.com"), Now, 24).Email.ShouldBe("mona@example.com");
    }

    [Fact]
    public void ABadEmailTooLongAMessageAndNoConsentAreRefused()
    {
        Should.Throw<DomainException>(() => Lead.Create(1, "a", Input(phone: null, email: "not-an-email"), Now, 24));
        Should.Throw<DomainException>(() => Lead.Create(1, "a", Input(message: new string('x', Lead.MessageMaxLength + 1)), Now, 24));
        Should.Throw<DomainException>(() => Lead.Create(1, "a", Input(consent: " "), Now, 24));
        Should.Throw<DomainException>(() => Lead.Create(1, "a", Input(), Now, 0));
    }

    [Fact]
    public void AFollowUpSetsTheStatusAndNoteAndBumpsTheVersion()
    {
        var lead = Lead.Create(1, "a", Input(), Now, 24);

        lead.Follow(LeadStatus.Contacted, "  called, viewing Friday ", Now.AddHours(1));

        lead.Status.ShouldBe(LeadStatus.Contacted);
        lead.Note.ShouldBe("called, viewing Friday");
        lead.Version.ShouldBe(1);
        lead.UpdatedAt.ShouldBe(Now.AddHours(1));
        Should.Throw<DomainException>(() => lead.Follow(LeadStatus.Closed, new string('n', Lead.NoteMaxLength + 1), Now));
    }
}
