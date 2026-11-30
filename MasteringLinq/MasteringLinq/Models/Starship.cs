using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace MasteringLinq.Models;

[Index("CompanyId", Name = "IX_Starships_CompanyId")]
public partial class Starship
{
    [Key]
    public int Id { get; set; }

    public int CompanyId { get; set; }

    [StringLength(100)]
    public string Name { get; set; } = null!;

    [StringLength(60)]
    public string Model { get; set; } = null!;

    public int CargoCapacity { get; set; }

    [Column(TypeName = "decimal(3, 1)")]
    public decimal HyperdriveRating { get; set; }

    public DateOnly BuiltOn { get; set; }

    public bool IsOperational { get; set; }

    [ForeignKey("CompanyId")]
    [InverseProperty("Starships")]
    public virtual Company Company { get; set; } = null!;

    [InverseProperty("Starship")]
    public virtual ICollection<StarshipCargo> StarshipCargos { get; set; } = new List<StarshipCargo>();
}
