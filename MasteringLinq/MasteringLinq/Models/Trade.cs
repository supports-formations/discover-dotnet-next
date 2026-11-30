using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace MasteringLinq.Models;

[Index("CompanyId", Name = "IX_Trades_CompanyId")]
[Index("GoodId", Name = "IX_Trades_GoodId")]
[Index("MarketId", Name = "IX_Trades_MarketId")]
public partial class Trade
{
    [Key]
    public long Id { get; set; }

    public int MarketId { get; set; }

    public int CompanyId { get; set; }

    public int GoodId { get; set; }

    public int TradeType { get; set; }

    public int Quantity { get; set; }

    [Column(TypeName = "decimal(18, 2)")]
    public decimal UnitPrice { get; set; }

    [Precision(0)]
    public DateTime TradedAt { get; set; }

    [ForeignKey("CompanyId")]
    [InverseProperty("Trades")]
    public virtual Company Company { get; set; } = null!;

    [ForeignKey("GoodId")]
    [InverseProperty("Trades")]
    public virtual Good Good { get; set; } = null!;

    [ForeignKey("MarketId")]
    [InverseProperty("Trades")]
    public virtual Market Market { get; set; } = null!;
}
