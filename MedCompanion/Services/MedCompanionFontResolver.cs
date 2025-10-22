using System;
using System.IO;
using PdfSharp.Fonts;

namespace MedCompanion.Services
{
    /// <summary>
    /// FontResolver personnalisé pour PdfSharp
    /// Permet d'utiliser des polices par défaut sans avoir besoin des fichiers de polices
    /// </summary>
    public class MedCompanionFontResolver : IFontResolver
    {
        public byte[] GetFont(string faceName)
        {
            // Utiliser une police simple intégrée dans le système
            // Pour simplifier, on retourne null et on laisse PdfSharp utiliser ses polices de base
            return null;
        }

        public FontResolverInfo ResolveTypeface(string familyName, bool isBold, bool isItalic)
        {
            // Mapper tous les noms de polices vers une police de base PDF
            // Les polices de base PDF sont toujours disponibles
            string faceName = "Courier"; // Police de base PDF toujours disponible
            
            if (familyName.Contains("Helvetica") || familyName.Contains("Arial"))
            {
                faceName = "Helvetica";
            }
            else if (familyName.Contains("Times"))
            {
                faceName = "Times-Roman";
            }
            else if (familyName.Contains("Courier"))
            {
                faceName = "Courier";
            }

            // Retourner les informations de résolution
            return new FontResolverInfo(faceName);
        }
    }
}
