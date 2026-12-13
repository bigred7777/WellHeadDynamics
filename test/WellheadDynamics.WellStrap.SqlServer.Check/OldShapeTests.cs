using System;
using System.Data;
using Shouldly;
using Xunit;

namespace WellheadDynamics.WellStrap.SqlServerCheck;

public class OldShapeTests
{
    /// <summary>
    /// Left to itself the database library sends a decimal as decimal(18,2), which turned 0.825 into
    /// 0.83 on the way in. The old columns were decimal(9,8), and the values must be sent as that.
    /// </summary>
    [Fact]
    public void An_old_interest_is_sent_with_the_columns_own_eight_decimal_places()
    {
        var sent = OldShape.Interest("@netOil", 0.8125m);
        sent.SqlDbType.ShouldBe(SqlDbType.Decimal);
        sent.Precision.ShouldBe((byte)9);
        sent.Scale.ShouldBe((byte)8);
        sent.Value.ShouldBe(0.8125m);
    }

    [Fact]
    public void No_interest_is_sent_as_null()
    {
        OldShape.Interest("@netOil", null).Value.ShouldBe(DBNull.Value);
    }
}
