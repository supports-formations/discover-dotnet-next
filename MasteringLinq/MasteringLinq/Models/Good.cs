using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace MasteringLinq.Models;

[Index("Sku", Name = "UX_Goods_Sku", IsUnique = true)]
public partial class Good
{
    [Key]
    public int Id { get; set; }

    [StringLength(20)]
    [Unicode(false)]
    public string Sku { get; set; } = null!;

    [StringLength(120)]
    public string Name { get; set; } = null!;

    public int Category { get; set; }

    [Column(TypeName = "decimal(18, 2)")]
    public decimal BasePrice { get; set; }

    [Column(TypeName = "decimal(10, 2)")]
    public decimal WeightKg { get; set; }

    public bool IsContraband { get; set; }

    public bool IsPerishable { get; set; }

    [InverseProperty("Good")]
    public virtual ICollection<MarketGood> MarketGoods { get; set; } = new List<MarketGood>();

    [InverseProperty("Good")]
    public virtual ICollection<StarshipCargo> StarshipCargos { get; set; } = new List<StarshipCargo>();

    [InverseProperty("Good")]
    public virtual ICollection<Trade> Trades { get; set; } = new List<Trade>();
}
