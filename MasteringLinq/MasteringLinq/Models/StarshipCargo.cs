using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace MasteringLinq.Models;

[PrimaryKey("StarshipId", "GoodId", "MarketId")]
[Index("GoodId", Name = "IX_StarshipCargos_GoodId")]
[Index("MarketId", Name = "IX_StarshipCargos_MarketId")]
public partial class StarshipCargo
{
    [Key]
    public int StarshipId { get; set; }

    [Key]
    public int GoodId { get; set; }

    [Key]
    public int MarketId { get; set; }

    public int Quantity { get; set; }

    [Precision(0)]
    public DateTime LoadedAt { get; set; }

    [ForeignKey("GoodId")]
    [InverseProperty("StarshipCargos")]
    public virtual Good Good { get; set; } = null!;

    [ForeignKey("MarketId")]
    [InverseProperty("StarshipCargos")]
    public virtual Market Market { get; set; } = null!;

    [ForeignKey("StarshipId")]
    [InverseProperty("StarshipCargos")]
    public virtual Starship Starship { get; set; } = null!;
}
