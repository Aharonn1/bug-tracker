namespace MyBackendApi.Models.Entities;

// כמה פעמים תקלה דווחה בכל שעה (UTC) ביממה האחרונה - הבסיס לזיהוי זינוק
public class IncidentHourlyCount
{
    public long IncidentId { get; set; }
    public DateTime HourStart { get; set; }
    public int Count { get; set; }

    public virtual SystemErrorIncident Incident { get; set; } = null!;
}
