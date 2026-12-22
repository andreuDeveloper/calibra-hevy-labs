export type Confidence = 'none' | 'rough' | 'fair' | 'solid';
export type FactorMethod = 'none' | 'overlap' | 'adjacent';
export type AssignmentSource = 'base' | 'tag' | 'manual' | 'detected';

export interface Me {
  authenticated: boolean;
  hevyConfigured: boolean;
  username?: string;
  profilePic?: string | null;
  isDemo?: boolean;
  connected?: boolean;
  lastSyncAt?: string | null;
  syncing?: boolean;
  /** Workouts stored so far, only while a sync runs. */
  importedWorkouts?: number | null;
  syncError?: string | null;
}

export interface ProfileSummary {
  id: string | null;
  name: string;
  tag: string;
  brand: string | null;
  model: string | null;
  sessionCount: number;
  factor: number | null;
  confidence: Confidence;
  method: FactorMethod;
  sampleSize: number;
  bestE1Rm: number | null;
  bestWeight: number | null;
  bestWeightReps: number | null;
  bestDate: string | null;
  lastWeight: number | null;
  lastReps: number | null;
  lastDate: string | null;
}

export interface ExerciseSummary {
  templateId: string;
  title: string;
  equipment: string | null;
  isMachine: boolean;
  sessionCount: number;
  lastDate: string | null;
  profiles: ProfileSummary[];
  pendingWrites: number;
  reviewItems: number;
}

export interface Overview {
  exercises: ExerciseSummary[];
  workoutCount: number;
  firstDate: string | null;
  lastDate: string | null;
  reviewCount: number;
  pendingWrites: number;
}

export interface Session {
  workoutId: string;
  exerciseIndex: number;
  workoutTitle: string;
  date: string;
  topWeight: number | null;
  topReps: number | null;
  e1Rm: number | null;
  baseEquivalent: number | null;
  profileId: string | null;
  source: AssignmentSource;
  notes: string[];
  uncertain: boolean;
  expected: number | null;
  suggestedProfileId: string | null;
  pendingWrite: boolean;
}

export interface ExerciseDetail {
  templateId: string;
  title: string;
  equipment: string | null;
  isMachine: boolean;
  profiles: ProfileSummary[];
  sessions: Session[];
}

export interface OccRef {
  workoutId: string;
  exerciseIndex: number;
  date: string;
}

export interface Step {
  key: string;
  templateId: string;
  exerciseTitle: string;
  lastBefore: string;
  firstAfter: string;
  levelBefore: number;
  levelAfter: number;
  ratio: number;
  before: OccRef[];
  after: OccRef[];
}

export interface GymChange {
  key: string;
  date: string;
  steps: Step[];
}

export interface Alternation {
  key: string;
  templateId: string;
  exerciseTitle: string;
  lowLevel: number;
  highLevel: number;
  low: OccRef[];
  high: OccRef[];
}

export interface UnknownTag {
  key: string;
  templateId: string;
  exerciseTitle: string;
  tag: string;
  occurrences: OccRef[];
  sameTagProfileName: string | null;
  closestTag: string | null;
}

export interface Uncertain {
  key: string;
  templateId: string;
  exerciseTitle: string;
  workoutId: string;
  exerciseIndex: number;
  date: string;
  e1Rm: number;
  expected: number;
  currentProfileId: string | null;
  currentProfileName: string;
  suggestedProfileId: string | null;
  suggestedProfileName: string | null;
}

export interface Review {
  gymChanges: GymChange[];
  steps: Step[];
  alternations: Alternation[];
  unknownTags: UnknownTag[];
  uncertain: Uncertain[];
  count: number;
}

export interface Profile {
  id: string;
  name: string;
  brand: string | null;
  model: string | null;
  tag: string;
  templateId: string;
  exerciseTitle?: string;
  sessionCount?: number;
  factor?: number | null;
  confidence?: Confidence;
}

export interface WriteItem {
  workoutId: string;
  exerciseIndex: number;
}

export interface WritePreviewItem extends WriteItem {
  date: string;
  exerciseTitle: string;
  targetTag: string | null;
  currentNotes: string[];
  newNotes: string[];
  skipReason: string | null;
}

export interface WritePreview {
  items: WritePreviewItem[];
  privacyUnknown: boolean;
  isDemo: boolean;
}

export interface WriteResult extends WriteItem {
  status: 'written' | 'unchanged' | 'skipped' | 'error';
  message: string | null;
}

export interface NoteWrite {
  id: string;
  workoutId: string;
  exerciseIndex: number;
  exerciseTitle: string;
  workoutDate: string;
  originalNotes: string[];
  newNotes: string[];
  writtenAt: string;
  revertedAt: string | null;
}

export interface Alias {
  alias: string;
  tag: string;
}

export interface ConvertResult {
  weight: number | null;
  exact?: number;
  confidence?: Confidence;
  reason: string | null;
}
