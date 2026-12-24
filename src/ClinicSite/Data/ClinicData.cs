using ClinicSite.Models;

namespace ClinicSite.Data;

/// <summary>Content of the fictional clinic used in this demo (matches the clinic-api seed).</summary>
public static class ClinicData
{
    public const string Name = "Acolher";
    public const string Tagline = "Psychology Clinic";
    public const string Address = "Rua das Palmeiras, 123 — Room 4 · Centro, Londrina, PR, Brazil";
    public const string Phone = "+55 (43) 3000-0000";
    public const string WhatsApp = "+55 (43) 90000-0000";
    public const string Email = "contact@acolher.example";
    public const string OpeningHours = "Monday to Friday, 8 AM to 8 PM · Saturday, 8 AM to 12 PM";

    public static readonly IReadOnlyList<Service> Services =
    [
        new("individual", "Individual therapy",
            "A safe space to talk about anxiety, self-esteem, grief, relationships and times of change.",
            "🌿", 50, 180m, AllowsOnline: true),
        new("couples", "Couples therapy",
            "Helps couples communicate better, handle conflict and rebuild their agreements.",
            "🤝", 80, 260m, AllowsOnline: true),
        new("child", "Child psychology",
            "Play-based sessions for children aged 4 to 12, with ongoing guidance for parents and caregivers.",
            "🧸", 50, 190m, AllowsOnline: false),
        new("assessment", "Psychological assessment",
            "Initial interview of the assessment process, with standardised tests and a written report at the end.",
            "📋", 90, 320m, AllowsOnline: false),
    ];

    private static IReadOnlyList<WorkingHours> Week(DayOfWeek[] days, int fromHour, int toHour) =>
        days.Select(d => new WorkingHours(d, new TimeOnly(fromHour, 0), new TimeOnly(toHour, 0))).ToList();

    public static readonly IReadOnlyList<Professional> Professionals =
    [
        new("marina", "Marina Costa", "CRP 08/00001", "Cognitive Behavioural Therapy",
            "Works with adults and couples, mainly on anxiety, stress and relationships.",
            ["individual", "couples"],
            [
                ..Week([DayOfWeek.Monday, DayOfWeek.Wednesday, DayOfWeek.Friday], 8, 12),
                ..Week([DayOfWeek.Monday, DayOfWeek.Wednesday], 14, 18),
            ]),
        new("rafael", "Rafael Lima", "CRP 08/00002", "Psychoanalysis",
            "Works with adults and teenagers on self-knowledge, grief and identity issues.",
            ["individual", "assessment"],
            [
                ..Week([DayOfWeek.Tuesday, DayOfWeek.Thursday], 13, 20),
                ..Week([DayOfWeek.Saturday], 8, 12),
            ]),
        new("beatriz", "Beatriz Nogueira", "CRP 08/00003", "Child Psychology and Behaviour Analysis",
            "Works with children and guides families on development, school and behaviour.",
            ["child", "assessment", "individual"],
            [
                ..Week([DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Thursday], 8, 12),
                ..Week([DayOfWeek.Friday], 14, 19),
            ]),
    ];

    public static readonly IReadOnlyList<(string Question, string Answer)> Faq =
    [
        ("How does the first session work?",
         "It's a conversation to understand what brought you here, explain how therapy works and agree on how often you'll meet."),
        ("Do online sessions work as well as in-person ones?",
         "For most needs, yes. Online sessions are held by video call on a secure platform; all you need is a private space and a good connection."),
        ("Do you accept health insurance?",
         "Sessions are private-pay. We issue a receipt so you can claim a refund from your health plan."),
        ("Is what I say in session confidential?",
         "Yes. Confidentiality is an ethical duty of psychologists, set out in the Brazilian Code of Professional Ethics for Psychologists."),
        ("Can I reschedule or cancel?",
         "Yes, free of charge, with at least 24 hours' notice, by phone or WhatsApp."),
    ];
}
