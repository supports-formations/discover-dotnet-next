using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace MasteringLinq.Models;

[Index("SectorId", Name = "IX_StarSystems_SectorId")]
public partial class StarSystem
{
    [Key]
    public int Id { get; set; }

    public int SectorId { get; set; }

    [StringLength(100)]
    public string Name { get; set; } = null!;

    public int StarType { get; set; }

    public double X { get; set; }

    public double Y { get; set; }

    public double Z { get; set; }

    [InverseProperty("StarSystem")]
    public virtual ICollection<Planet> Planets { get; set; } = new List<Planet>();

    [ForeignKey("SectorId")]
    [InverseProperty("StarSystems")]
    public virtual Sector Sector { get; set; } = null!;
}
