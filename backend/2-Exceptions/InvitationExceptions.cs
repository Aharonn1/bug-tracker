namespace MyBackendApi.Exceptions;

public sealed class InvitationNotAllowedException(string message) : Exception(message);

public sealed class InvitationEmailNotSentException()
    : Exception("ההזמנה לא נשלחה כי שליחת המייל נכשלה - נסו שוב, ואם זה חוזר פנו למנהל המערכת");

public sealed class InvalidOrExpiredInvitationException()
    : Exception("ההזמנה לא בתוקף או שכבר נעשה בה שימוש - בקשו ממנהל/ת המשרד הזמנה חדשה");
