using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace MasteringLinq.Models;

[PrimaryKey("MarketId", "GoodId")]
[Index("GoodId", Name = "IX_MarketGoods_GoodId")]
public partial class MarketGood
{
    [Key]
    public int MarketId { get; set; }

    [Key]
    public int GoodId { get; set; }

    public int Stock { get; set; }

    [Column(TypeName = "decimal(18, 2)")]
    public decimal Price { get; set; }

    [Precision(0)]
    public DateTime UpdatedAt { get; set; }

    [ForeignKey("GoodId")]
    [InverseProperty("MarketGoods")]
    public virtual Good Good { get; set; } = null!;

    [ForeignKey("MarketId")]
    [InverseProperty("MarketGoods")]
    public virtual Market Market { get; set; } = null!;
}
