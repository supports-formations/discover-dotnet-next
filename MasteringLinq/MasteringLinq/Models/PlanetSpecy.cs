using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace MasteringLinq.Models;

[PrimaryKey("PlanetId", "SpeciesId")]
[Index("SpeciesId", Name = "IX_PlanetSpecies_SpeciesId")]
public partial class PlanetSpecy
{
    [Key]
    public int PlanetId { get; set; }

    [Key]
    public int SpeciesId { get; set; }

    public long Population { get; set; }

    public bool IsNative { get; set; }

    [ForeignKey("PlanetId")]
    [InverseProperty("PlanetSpecies")]
    public virtual Planet Planet { get; set; } = null!;

    [ForeignKey("SpeciesId")]
    [InverseProperty("PlanetSpecies")]
    public virtual Species Species { get; set; } = null!;
}
