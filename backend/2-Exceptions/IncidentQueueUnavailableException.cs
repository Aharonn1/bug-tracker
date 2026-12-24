namespace MyBackendApi.Exceptions;

// הדיווח לא נשמר, ולכן אסור להחזיר 202. 503 גורם לדפדפן (errorReporting.ts)
// ול-Azure Monitor לשמור את הדיווח אצלם ולנסות שוב
public sealed class IncidentQueueUnavailableException(Exception inner)
    : Exception("לא ניתן לשמור את הדיווח כרגע. נסו שוב בעוד רגע.", inner);
