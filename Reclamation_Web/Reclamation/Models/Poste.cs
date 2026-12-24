namespace Reclamation;
public class Poste { public int Id { get; set; } public string Mac { get; set; } = ""; public string Nom { get; set; } = ""; public int GlpiUserId { get; set; }
    public int TypeReclId { get; set; } public TypeRecl? TypeRecl { get; set; } }
