export interface ClaudeCodeDigestItemDto {
  name: string;
  description: string;
}

export interface ClaudeCodeDigestDto {
  weekSlug: string;
  dateRangeText: string;
  items: ClaudeCodeDigestItemDto[];
  sourceUrl: string;
  detectedAt: string;
}
