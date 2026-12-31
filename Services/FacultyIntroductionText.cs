using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace GradeProgressMonitoring.Services
{
    // Private editor fields; published content is a separate snapshot.
    public sealed class FacultyIntroductionDraft
    {
        public string Tone { get; set; } = "Warm";
        public string HighestDegree { get; set; } = "";
        public string HighestDegreeInstitution { get; set; } = "";
        public string CurrentDegree { get; set; } = "";
        public string CurrentDegreeInstitution { get; set; } = "";
        public string ProfessionalCredentials { get; set; } = "";
        public string Expertise { get; set; } = "";
        public string Experience { get; set; } = "";
        public string Achievements { get; set; } = "";
        public string PersonalLife { get; set; } = "";
        public string Interests { get; set; } = "";
        public string TeachingPhilosophy { get; set; } = "";
        public string Advice { get; set; } = "";
        public string Article { get; set; } = "";
        public string PhotoBase64 { get; set; } = "";
        public string PhotoCaption { get; set; } = "";
        public bool PhotoConsent { get; set; }
    }

    public sealed record FacultyPublishedIntroduction(
        string Article, string PhotoBase64, string PhotoCaption);

    public static class FacultyIntroductionText
    {
        public const int MaxPhotoBytes = 1024 * 1024;
        public const int MaxArticleCharacters = 12000;

        // Nothing is inferred about the instructor. Unfilled fields are omitted.
        public static string Generate(string instructorName, FacultyIntroductionDraft draft)
        {
            var paragraphs = new List<string>();
            var name = Line(instructorName);
            paragraphs.Add(draft.Tone switch
            {
                "Professional" => $"My name is {name}, and I will be your instructor. I would like to introduce myself and share some of my academic and professional background.",
                "Inspirational" => $"Hello! I am {name}, and I am excited to begin this learning journey with you. Allow me to share a little about my own journey.",
                _ => $"Hello and welcome! My name is {name}, and I am happy to be your instructor. I would like to share a little about myself so we can get to know one another."
            });

            var education = new List<string>();
            if (!string.IsNullOrWhiteSpace(draft.HighestDegree))
                education.Add(Sentence("My highest completed degree is " + Line(draft.HighestDegree) + (string.IsNullOrWhiteSpace(draft.HighestDegreeInstitution) ? "" : " from " + Line(draft.HighestDegreeInstitution))));
            if (!string.IsNullOrWhiteSpace(draft.CurrentDegree))
                education.Add(Sentence("I am currently pursuing " + Line(draft.CurrentDegree) + (string.IsNullOrWhiteSpace(draft.CurrentDegreeInstitution) ? "" : " at " + Line(draft.CurrentDegreeInstitution))));
            AddParagraph(paragraphs, education);

            var professional = new List<string>();
            if (!string.IsNullOrWhiteSpace(draft.ProfessionalCredentials)) professional.Add(Sentence("My professional qualifications include " + Line(draft.ProfessionalCredentials)));
            if (!string.IsNullOrWhiteSpace(draft.Expertise)) professional.Add(Sentence("My areas of expertise include " + Line(draft.Expertise)));
            if (!string.IsNullOrWhiteSpace(draft.Experience)) professional.Add(Sentence(draft.Experience));
            AddParagraph(paragraphs, professional);

            if (!string.IsNullOrWhiteSpace(draft.Achievements))
                paragraphs.Add(Sentence(draft.Achievements));

            var personal = new List<string>();
            if (!string.IsNullOrWhiteSpace(draft.PersonalLife)) personal.Add(Sentence(draft.PersonalLife));
            if (!string.IsNullOrWhiteSpace(draft.Interests)) personal.Add(Sentence("Outside of work, some of my interests are " + Line(draft.Interests)));
            AddParagraph(paragraphs, personal);

            var guidance = new List<string>();
            if (!string.IsNullOrWhiteSpace(draft.TeachingPhilosophy)) guidance.Add(Sentence(draft.TeachingPhilosophy));
            if (!string.IsNullOrWhiteSpace(draft.Advice)) guidance.Add(Sentence(draft.Advice));
            AddParagraph(paragraphs, guidance);

            paragraphs.Add(draft.Tone switch
            {
                "Professional" => "I look forward to our work together and wish you a productive learning experience.",
                "Inspirational" => "I look forward to learning together. Let us approach our challenges with curiosity, effort, and an openness to growth.",
                _ => "I look forward to getting to know you and learning together throughout our class."
            });
            return string.Join("\n\n", paragraphs);
        }

        private static string Line(string? value) =>
            string.Join(" ", (value ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).TrimEnd('.', '!', '?');
        private static string Sentence(string? value)
        {
            var text = (value ?? "").Trim();
            return text.Length == 0 || ".!?".Contains(text[^1]) ? text : text + ".";
        }
        private static void AddParagraph(List<string> paragraphs, List<string> sentences)
        {
            if (sentences.Count > 0) paragraphs.Add(string.Join(" ", sentences));
        }

        // Enforce limits on the server, not merely via maxlength attributes.
        public static FacultyIntroductionDraft Validate(FacultyIntroductionDraft input, bool publish)
        {
            string Check(string? value, int max, string label)
            {
                var text = (value ?? "").Replace("\r\n", "\n").Replace("\r", "\n").Trim();
                if (text.Length > max || text.Any(c => char.IsControl(c) && c != '\n' && c != '\t'))
                    throw new InvalidOperationException($"{label} must contain at most {max} characters and valid text.");
                return text;
            }

            var d = new FacultyIntroductionDraft
            {
                Tone = input.Tone is "Warm" or "Professional" or "Inspirational" ? input.Tone : "Warm",
                HighestDegree = Check(input.HighestDegree, 200, "Highest degree"),
                HighestDegreeInstitution = Check(input.HighestDegreeInstitution, 200, "Degree institution"),
                CurrentDegree = Check(input.CurrentDegree, 200, "Degree in progress"),
                CurrentDegreeInstitution = Check(input.CurrentDegreeInstitution, 200, "Current institution"),
                ProfessionalCredentials = Check(input.ProfessionalCredentials, 800, "Professional qualifications"),
                Expertise = Check(input.Expertise, 500, "Expertise"),
                Experience = Check(input.Experience, 1500, "Experience"),
                Achievements = Check(input.Achievements, 1500, "Achievements"),
                PersonalLife = Check(input.PersonalLife, 1500, "Personal background"),
                Interests = Check(input.Interests, 600, "Interests"),
                TeachingPhilosophy = Check(input.TeachingPhilosophy, 1500, "Teaching philosophy"),
                Advice = Check(input.Advice, 1500, "Advice"),
                Article = Check(input.Article, MaxArticleCharacters, "Introduction"),
                PhotoCaption = Check(input.PhotoCaption, 250, "Photo caption"),
                PhotoBase64 = input.PhotoBase64 ?? "",
                PhotoConsent = input.PhotoConsent
            };

            if (d.PhotoBase64.Length > 4 * ((MaxPhotoBytes + 2) / 3))
                throw new InvalidOperationException("The photograph is too large (maximum 1 MB after resizing).");
            if (d.PhotoBase64.Length > 0)
            {
                byte[] bytes;
                try { bytes = Convert.FromBase64String(d.PhotoBase64); }
                catch (FormatException) { throw new InvalidOperationException("Invalid photograph data."); }
                if (bytes.Length > MaxPhotoBytes || bytes.Length < 5 ||
                    bytes[0] != 0xff || bytes[1] != 0xd8 || bytes[2] != 0xff ||
                    bytes[^2] != 0xff || bytes[^1] != 0xd9)
                    throw new InvalidOperationException("Upload a valid JPEG photograph, resized to at most 1 MB.");
                d.PhotoBase64 = Convert.ToBase64String(bytes);
                if (publish && !d.PhotoConsent)
                    throw new InvalidOperationException("Confirm permission to share the photograph before publishing.");
            }
            else
            {
                d.PhotoCaption = "";
                d.PhotoConsent = false;
            }
            if (publish && string.IsNullOrWhiteSpace(d.Article))
                throw new InvalidOperationException("Generate or write your introduction before publishing.");
            return d;
        }
    }
}
