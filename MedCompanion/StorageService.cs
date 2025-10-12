using System;
using System.IO;
using System.Linq;
using System.Text;

namespace MedCompanion
{
    public class StorageService
    {
        private readonly string _baseDirectory;

        public StorageService()
        {
            var documentsPath = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            _baseDirectory = Path.Combine(documentsPath, "MedCompanion", "patients");
        }

        /// <summary>
        /// Normalise le nom complet pour créer un nom de dossier valide
        /// Ex: "Yanis Dupont" -> "Dupont_Yanis"
        /// </summary>
        private string NormalizePatientName(string nomComplet)
        {
            var parts = nomComplet.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            
            if (parts.Length >= 2)
            {
                // Dernier mot = nom de famille, le reste = prénom
                var prenom = string.Join("_", parts.Take(parts.Length - 1));
                var nom = parts.Last();
                return $"{nom}_{prenom}";
            }
            
            // Si un seul mot, on l'utilise tel quel
            return parts[0].Replace(" ", "_");
        }

        /// <summary>
        /// Obtient le chemin du dossier pour un patient
        /// </summary>
        public string GetPatientDirectory(string nomComplet)
        {
            var normalizedName = NormalizePatientName(nomComplet);
            var year = DateTime.Now.Year.ToString();
            return Path.Combine(_baseDirectory, normalizedName, year);
        }

        /// <summary>
        /// Sauvegarde une note structurée
        /// </summary>
        public (bool success, string message, string? filePath) SaveStructuredNote(
            string nomComplet, 
            string noteStructuree)
        {
            try
            {
                var patientDir = GetPatientDirectory(nomComplet);
                Directory.CreateDirectory(patientDir);

                var now = DateTime.Now;
                var normalizedName = NormalizePatientName(nomComplet);
                var baseFileName = $"{now:yyyy-MM-dd_HHmm}_{normalizedName}.md";
                var filePath = Path.Combine(patientDir, baseFileName);

                // Gérer les doublons avec suffixes -v2, -v3, etc.
                int version = 2;
                while (File.Exists(filePath))
                {
                    var fileNameWithoutExt = Path.GetFileNameWithoutExtension(baseFileName);
                    filePath = Path.Combine(patientDir, $"{fileNameWithoutExt}-v{version}.md");
                    version++;
                }

                // Créer le contenu avec en-tête YAML
                var content = new StringBuilder();
                content.AppendLine("---");
                content.AppendLine($"patient: \"{nomComplet}\"");
                content.AppendLine($"date: \"{now:yyyy-MM-ddTHH:mm}\"");
                content.AppendLine("source: \"MedCompanion\"");
                content.AppendLine("type: \"note-structuree\"");
                content.AppendLine("version: \"1\"");
                content.AppendLine("---");
                content.AppendLine();
                content.AppendLine(noteStructuree);

                File.WriteAllText(filePath, content.ToString(), Encoding.UTF8);

                return (true, $"Enregistré → {filePath}", filePath);
            }
            catch (UnauthorizedAccessException)
            {
                return (false, "Erreur: Accès refusé. Vérifiez les permissions du dossier.", null);
            }
            catch (IOException ex)
            {
                return (false, $"Erreur d'écriture: {ex.Message}", null);
            }
            catch (Exception ex)
            {
                return (false, $"Erreur inattendue: {ex.Message}", null);
            }
        }

        /// <summary>
        /// Ouvre le dossier du patient dans l'Explorateur Windows
        /// </summary>
        public (bool success, string message) OpenPatientDirectory(string nomComplet)
        {
            try
            {
                var patientDir = GetPatientDirectory(nomComplet);
                
                if (!Directory.Exists(patientDir))
                {
                    Directory.CreateDirectory(patientDir);
                }

                System.Diagnostics.Process.Start("explorer.exe", patientDir);
                return (true, "Dossier ouvert");
            }
            catch (Exception ex)
            {
                return (false, $"Erreur lors de l'ouverture du dossier: {ex.Message}");
            }
        }
    }
}
