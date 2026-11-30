using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace MasteringLinq.Models;

[PrimaryKey("FactionId", "PlanetId")]
[Index("PlanetId", Name = "IX_FactionPlanets_PlanetId")]
public partial class FactionPlanet
{
    [Key]
    public int FactionId { get; set; }

    [Key]
    public int PlanetId { get; set; }

    [Column(TypeName = "decimal(5, 2)")]
    public decimal Influence { get; set; }

    public DateOnly ControlSince { get; set; }

    public bool IsCapital { get; set; }

    [ForeignKey("FactionId")]
    [InverseProperty("FactionPlanets")]
    public virtual Faction Faction { get; set; } = null!;

    [ForeignKey("PlanetId")]
    [InverseProperty("FactionPlanets")]
    public virtual Planet Planet { get; set; } = null!;
}
