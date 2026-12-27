const TIER_BY_DTU: Record<number, string> = { 5: 'Basic', 10: 'Standard S0', 20: 'Standard S1', 50: 'Standard S2', 100: 'Standard S3' };

export function describeSqlTier(dtuLimit: number): string {
  const tier = TIER_BY_DTU[dtuLimit];
  return tier ? `${tier} (${dtuLimit} DTU)` : `${dtuLimit} DTU`;
}
