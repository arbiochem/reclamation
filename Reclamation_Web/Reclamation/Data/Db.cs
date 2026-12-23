using Microsoft.EntityFrameworkCore;
namespace Reclamation;
public class Db(DbContextOptions<Db> o) : DbContext(o)
{
    public DbSet<TypeRecl> Types => Set<TypeRecl>();
    public DbSet<Poste> Postes => Set<Poste>();
    public DbSet<Demande> Demandes => Set<Demande>();
}
