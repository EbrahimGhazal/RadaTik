using RadaTik.Helpers;
using RadaTik.Models;
using Xunit;

namespace RadaTik.Tests.Helpers;

public sealed class ShamCashFundingHintsTests
{
    [Theory]
    [InlineData("شام كاش", true)]
    [InlineData("دفع شام كاش", true)]
    [InlineData("تحويل بنكي", false)]
    [InlineData("كاش", false)]
    [InlineData(null, false)]
    public void IsShamCashMethodName_Detects_Sham_Cash(string? name, bool expected)
    {
        Assert.Equal(expected, ShamCashFundingHints.IsShamCashMethodName(name));
        Assert.Equal(expected, ShamCashFundingHints.IsShamCashMethod(new PaymentMethod { Name = name ?? "" }));
    }
}
