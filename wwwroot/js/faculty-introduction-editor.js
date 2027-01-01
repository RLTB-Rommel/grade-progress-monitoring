// Reads only the current teacher's visible introduction editor.
// Stream the JSON to avoid the SignalR message size limit for long text.
export function readIntroductionEditor(includeArticle) {
    const editor = document.querySelector(".intro-editor");
    if (!editor) throw new Error("The introduction editor is unavailable.");

    const ids = {
        HighestDegree: "intro-highestdegree",
        HighestDegreeInstitution: "intro-highestdegreeinstitution",
        CurrentDegree: "intro-currentdegree",
        CurrentDegreeInstitution: "intro-currentdegreeinstitution",
        ProfessionalCredentials: "intro-professionalcredentials",
        Expertise: "intro-expertise",
        Experience: "intro-experience",
        Achievements: "intro-achievements",
        PersonalLife: "intro-personallife",
        Interests: "intro-interests",
        TeachingPhilosophy: "intro-teachingphilosophy",
        Advice: "intro-advice",
        Tone: "intro-tone"
    };

    const values = {};
    for (const [key, id] of Object.entries(ids)) {
        const field = editor.querySelector("#" + id);
        if (!field) throw new Error("A required introduction field is missing.");
        values[key] = field.value;
    }

    if (includeArticle) {
        const article = editor.querySelector("#intro-article");
        if (!article) throw new Error("The editable introduction is missing.");
        values.Article = article.value;
    }

    const caption = editor.querySelector("#intro-caption");
    const consent = editor.querySelector("#intro-photo-consent");
    if (caption) values.PhotoCaption = caption.value;
    if (consent) values.PhotoConsent = consent.checked ? "true" : "false";

    return DotNet.createJSStreamReference(
        new Blob([JSON.stringify(values)], { type: "application/json" })
    );
}
