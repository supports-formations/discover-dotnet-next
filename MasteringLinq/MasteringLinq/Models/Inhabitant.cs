using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace MasteringLinq.Models;

[Index("FactionId", Name = "IX_Inhabitants_FactionId")]
[Index("PlanetId", Name = "IX_Inhabitants_PlanetId")]
[Index("SpeciesId", Name = "IX_Inhabitants_SpeciesId")]
public partial class Inhabitant
{
    [Key]
    public int Id { get; set; }

    public int PlanetId { get; set; }

    public int SpeciesId { get; set; }

    public int? FactionId { get; set; }

    [StringLength(50)]
    public string FirstName { get; set; } = null!;

    [StringLength(50)]
    public string LastName { get; set; } = null!;

    public int BirthYear { get; set; }

    public int Gender { get; set; }

    [Column(TypeName = "decimal(18, 2)")]
    public decimal Credits { get; set; }

    public int? MidiChlorians { get; set; }

    public bool IsActive { get; set; }

    [InverseProperty("OwnerInhabitant")]
    public virtual ICollection<Company> Companies { get; set; } = new List<Company>();

    [ForeignKey("FactionId")]
    [InverseProperty("Inhabitants")]
    public virtual Faction? Faction { get; set; }

    [ForeignKey("PlanetId")]
    [InverseProperty("Inhabitants")]
    public virtual Planet Planet { get; set; } = null!;

    [ForeignKey("SpeciesId")]
    [InverseProperty("Inhabitants")]
    public virtual Species Species { get; set; } = null!;
}
