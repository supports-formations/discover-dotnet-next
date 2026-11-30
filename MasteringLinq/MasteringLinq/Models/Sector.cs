using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace MasteringLinq.Models;

[Index("Code", Name = "UX_Sectors_Code", IsUnique = true)]
public partial class Sector
{
    [Key]
    public int Id { get; set; }

    [StringLength(16)]
    [Unicode(false)]
    public string Code { get; set; } = null!;

    [StringLength(100)]
    public string Name { get; set; } = null!;

    public int Region { get; set; }

    public int DangerLevel { get; set; }

    [InverseProperty("Sector")]
    public virtual ICollection<StarSystem> StarSystems { get; set; } = new List<StarSystem>();
}
