using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace MasteringLinq.Models;

[Index("HeadquartersId", Name = "IX_Companies_HeadquartersId")]
[Index("OwnerInhabitantId", Name = "IX_Companies_OwnerInhabitantId")]
public partial class Company
{
    [Key]
    public int Id { get; set; }

    public int HeadquartersId { get; set; }

    public int? OwnerInhabitantId { get; set; }

    [StringLength(120)]
    public string Name { get; set; } = null!;

    public DateOnly FoundedOn { get; set; }

    public int Reputation { get; set; }

    [Column(TypeName = "decimal(18, 2)")]
    public decimal Capital { get; set; }

    [ForeignKey("HeadquartersId")]
    [InverseProperty("Companies")]
    public virtual Planet Headquarters { get; set; } = null!;

    [ForeignKey("OwnerInhabitantId")]
    [InverseProperty("Companies")]
    public virtual Inhabitant? OwnerInhabitant { get; set; }

    [InverseProperty("Company")]
    public virtual ICollection<Starship> Starships { get; set; } = new List<Starship>();

    [InverseProperty("Company")]
    public virtual ICollection<Trade> Trades { get; set; } = new List<Trade>();
}
