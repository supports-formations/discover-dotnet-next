using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace MasteringLinq.Models;

[Index("ParentFactionId", Name = "IX_Factions_ParentFactionId")]
public partial class Faction
{
    [Key]
    public int Id { get; set; }

    public int? ParentFactionId { get; set; }

    [StringLength(100)]
    public string Name { get; set; } = null!;

    public int Alignment { get; set; }

    public int FoundedYear { get; set; }

    [Column(TypeName = "decimal(18, 2)")]
    public decimal Treasury { get; set; }

    [InverseProperty("Faction")]
    public virtual ICollection<FactionPlanet> FactionPlanets { get; set; } = new List<FactionPlanet>();

    [InverseProperty("Faction")]
    public virtual ICollection<Inhabitant> Inhabitants { get; set; } = new List<Inhabitant>();

    [InverseProperty("ParentFaction")]
    public virtual ICollection<Faction> InverseParentFaction { get; set; } = new List<Faction>();

    [ForeignKey("ParentFactionId")]
    [InverseProperty("InverseParentFaction")]
    public virtual Faction? ParentFaction { get; set; }
}
