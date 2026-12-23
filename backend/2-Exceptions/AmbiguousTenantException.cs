namespace MyBackendApi.Exceptions;

// נזרק רק אחרי שהסיסמה אומתה, אז ההודעה לא חושפת כלום למי שמנחש אימיילים
public sealed class AmbiguousTenantException()
    : Exception("האימייל הזה רשום בכמה משרדים עם אותה סיסמה - פנו למנהל המערכת כדי לבחור את המשרד");
