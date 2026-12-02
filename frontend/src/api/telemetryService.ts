import type { AppServiceHealthMetricsDto, AzureHealthMonthlyDto, AzureHealthNarrativeDto, AzureServiceHealthDto, ClientTelemetryProbeDto, GatewayDiagnosticResult, OpsSummaryDto, SqlHealthMetricsDto, TelemetryDiagnosticReport } from '../types/telemetry.types';
import { API_BASE_URL, tenantHeaders } from '../config';
import { throwIfSessionExpired } from './sessionGuard';

const BASE_URL = `${API_BASE_URL}/api/Telemetry`;

export const telemetryService = {
  async probe(dto: ClientTelemetryProbeDto): Promise<TelemetryDiagnosticReport> {
    const res = await fetch(`${BASE_URL}/probe`, {
      method: 'POST',
      headers: tenantHeaders({
        'Content-Type': 'application/json',
        'Accept': 'application/json',
      }),
      body: JSON.stringify(dto),
    });

    if (!res.ok) { throwIfSessionExpired(res); throw new Error(`כשל בבדיקת איכות החיבור (${res.status})`); }
    return res.json();
  },

  async getOpsSummary(minutes: number): Promise<OpsSummaryDto | null> {
    const res = await fetch(`${BASE_URL}/ops-summary?minutes=${minutes}`, {
      headers: tenantHeaders({ Accept: 'application/json' }),
    });

    if (res.status === 204) return null;
    if (!res.ok) { throwIfSessionExpired(res); throw new Error(`כשל בטעינת נתוני ניטור (${res.status})`); }
    return res.json();
  },

  async getSqlHealthMetrics(hours: number): Promise<SqlHealthMetricsDto | null> {
    const res = await fetch(`${BASE_URL}/sql-health-metrics?hours=${hours}`, {
      headers: tenantHeaders({ Accept: 'application/json' }),
    });

    if (res.status === 204 || res.status === 403) return null;
    if (!res.ok) { throwIfSessionExpired(res); throw new Error(`כשל בטעינת מדדי Azure SQL (${res.status})`); }
    return res.json();
  },

  async getAppServiceHealthMetrics(hours: number): Promise<AppServiceHealthMetricsDto | null> {
    const res = await fetch(`${BASE_URL}/app-service-health-metrics?hours=${hours}`, {
      headers: tenantHeaders({ Accept: 'application/json' }),
    });

    if (res.status === 204 || res.status === 403) return null;
    if (!res.ok) { throwIfSessionExpired(res); throw new Error(`כשל בטעינת מדדי App Service (${res.status})`); }
    return res.json();
  },

  async getAzureServiceHealth(): Promise<AzureServiceHealthDto | null> {
    const res = await fetch(`${BASE_URL}/azure-service-health`, {
      headers: tenantHeaders({ Accept: 'application/json' }),
    });

    if (res.status === 204 || res.status === 403) return null;
    if (!res.ok) { throwIfSessionExpired(res); throw new Error(`כשל בטעינת סטטוס Azure Service Health (${res.status})`); }
    return res.json();
  },

  async getAzureHealthMonthly(year: number, month: number): Promise<AzureHealthMonthlyDto | null> {
    const res = await fetch(`${BASE_URL}/azure-health-monthly?year=${year}&month=${month}`, {
      headers: tenantHeaders({ Accept: 'application/json' }),
    });

    if (res.status === 403) return null;
    if (!res.ok) { throwIfSessionExpired(res); throw new Error(`כשל בטעינת מגמת בריאות Azure חודשית (${res.status})`); }
    return res.json();
  },

  // force=true (כפתור "הסבר מחדש") מדלג על ההסבר השמור ב-DB ומריץ ניתוח
  // AI טרי - אותו עיקרון בדיוק כמו diagnoseWithAgent על תקרית
  async getAzureHealthNarrative(year: number, month: number, force = false): Promise<AzureHealthNarrativeDto> {
    const res = await fetch(`${BASE_URL}/azure-health-narrative?year=${year}&month=${month}${force ? '&force=true' : ''}`, {
      method: 'POST',
      headers: tenantHeaders({ Accept: 'application/json' }),
    });

    if (!res.ok) {
      throwIfSessionExpired(res);
      const errorData = await res.json().catch(() => null);
      throw new Error(errorData?.message || errorData?.detail || `כשל בהפקת הסבר AI על בריאות Azure (${res.status})`);
    }
    return res.json();
  },

  // הסבר AI על חלון "24 שעות אחרונות" החי - בניגוד להסבר החודשי, אין קיבוע
  // תקופה (year/month), אז אין גם צורך בפרמטרים כאלה כאן; hours תואם למה
  // שכבר נשלח ל-sql-health-metrics/app-service-health-metrics הרגילים
  async getSqlHealthNarrative(hours: number, force = false): Promise<AzureHealthNarrativeDto | null> {
    const res = await fetch(`${BASE_URL}/sql-health-narrative?hours=${hours}${force ? '&force=true' : ''}`, {
      method: 'POST',
      headers: tenantHeaders({ Accept: 'application/json' }),
    });

    if (res.status === 204) return null;
    if (!res.ok) {
      throwIfSessionExpired(res);
      const errorData = await res.json().catch(() => null);
      throw new Error(errorData?.message || errorData?.detail || `כשל בהפקת הסבר AI על בריאות SQL (${res.status})`);
    }
    return res.json();
  },

  async getAppServiceHealthNarrative(hours: number, force = false): Promise<AzureHealthNarrativeDto | null> {
    const res = await fetch(`${BASE_URL}/app-service-health-narrative?hours=${hours}${force ? '&force=true' : ''}`, {
      method: 'POST',
      headers: tenantHeaders({ Accept: 'application/json' }),
    });

    if (res.status === 204) return null;
    if (!res.ok) {
      throwIfSessionExpired(res);
      const errorData = await res.json().catch(() => null);
      throw new Error(errorData?.message || errorData?.detail || `כשל בהפקת הסבר AI על בריאות App Service (${res.status})`);
    }
    return res.json();
  },

  async getNetMishpatStatus(): Promise<GatewayDiagnosticResult> {
    const res = await fetch(`${BASE_URL}/net-mishpat-status`, {
      headers: tenantHeaders({ Accept: 'application/json' }),
    });

    if (!res.ok) { throwIfSessionExpired(res); throw new Error(`כשל בבדיקת סטטוס נט המשפט (${res.status})`); }
    return res.json();
  },
};
