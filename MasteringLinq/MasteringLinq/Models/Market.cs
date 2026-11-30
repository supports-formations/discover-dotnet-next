using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace MasteringLinq.Models;

[Index("PlanetId", Name = "IX_Markets_PlanetId")]
public partial class Market
{
    [Key]
    public int Id { get; set; }

    public int PlanetId { get; set; }

    [StringLength(100)]
    public string Name { get; set; } = null!;

    public int Kind { get; set; }

    [Column(TypeName = "decimal(5, 2)")]
    public decimal TaxRate { get; set; }

    public bool IsBlackMarket { get; set; }

    public DateOnly OpenedOn { get; set; }

    [InverseProperty("Market")]
    public virtual ICollection<MarketGood> MarketGoods { get; set; } = new List<MarketGood>();

    [ForeignKey("PlanetId")]
    [InverseProperty("Markets")]
    public virtual Planet Planet { get; set; } = null!;

    [InverseProperty("Market")]
    public virtual ICollection<StarshipCargo> StarshipCargos { get; set; } = new List<StarshipCargo>();

    [InverseProperty("Market")]
    public virtual ICollection<Trade> Trades { get; set; } = new List<Trade>();
}
