using Ecommerce.Domain.Abstractions;
using Ecommerce.Domain.Orders;
using Ecommerce.Domain.Shared;

namespace Ecommerce.Domain.UnitTests.Orders;

public class AddressTests
{
    [Fact]
    public void Create_Should_KeepWhatWasTyped()
    {
        Address address = Address.Create(" Ayesha Rahman", "+880 1700-000000", "12 Lake Road", null, "Dhaka", null, "BD").Value;

        Assert.Equal(" Ayesha Rahman", address.FullName);
        Assert.Null(address.Line2);
        Assert.Null(address.PostalCode);
    }

    [Theory]
    [InlineData("", "0170", "Road", "Dhaka", "BD")]
    [InlineData("Ayesha", " ", "Road", "Dhaka", "BD")]
    [InlineData("Ayesha", "0170", null, "Dhaka", "BD")]
    [InlineData("Ayesha", "0170", "Road", "", "BD")]
    [InlineData("Ayesha", "012345678901234567890", "Road", "Dhaka", "BD")]
    [InlineData("Ayesha", "0170", "Road", "Dhaka", "bd")]
    [InlineData("Ayesha", "0170", "Road", "Dhaka", "XX")]
    public void Create_Should_ReturnInvalid_WhenAFieldIsMissingTooLongOrUnknown(
        string fullName, string phone, string? line1, string city, string country)
    {
        Result<Address> result = Address.Create(fullName, phone, line1, null, city, null, country);

        Assert.Equal(Address.Invalid, result.Error);
    }

    // PostgreSQL can't store it, so without this rule the save would fail.
    [Theory]
    [InlineData("Ayesha\0", "Flat 3", "1205")]
    [InlineData("Ayesha", "Flat\0 3", "1205")]
    [InlineData("Ayesha", "Flat 3", "12\005")]
    public void Create_Should_ReturnInvalid_WhenAFieldHasANulCharacter(string fullName, string line2, string postalCode)
    {
        Result<Address> result = Address.Create(fullName, "0170", "Road", line2, "Dhaka", postalCode, "BD");

        Assert.Equal(Address.Invalid, result.Error);
    }

    [Fact]
    public void ToString_Should_HoldNoPersonalData()
    {
        Address address = Address.Create("Ayesha Rahman", "01700000000", "12 Lake Road", null, "Dhaka", null, "BD").Value;

        Assert.Equal("Address", address.ToString());
    }

    // ISO 3166-1 has 249 alpha-2 codes.
    [Fact]
    public void Countries_Should_HoldEveryIsoCode()
    {
        Assert.Equal(249, Countries.All.Count);
        Assert.All(Countries.All, code => Assert.Equal(Address.CountryLength, code.Length));
    }

    [Theory]
    [InlineData("BD", true, false)]
    [InlineData("US", false, true)]
    [InlineData("XX", false, false)]
    public void IsDeliveredTo_Should_SplitTheCountriesBetweenTheMarkets(string code, bool bangladesh, bool international)
    {
        Assert.Equal(bangladesh, Countries.IsDeliveredTo(code, Market.Bangladesh));
        Assert.Equal(international, Countries.IsDeliveredTo(code, Market.International));
    }
}
