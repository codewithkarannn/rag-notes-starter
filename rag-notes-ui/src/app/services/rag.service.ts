import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';

export interface IngestResponse {
  message: string;
  fileName: string;
  totalChunksStored: number;
  previewFirstChunk: string;
}

export interface SourceChunk {
  fileName: string;
  chunkIndex: number;
  similarityScore: number;
  snippet: string;
}

export interface AskResponse {
  answer: string;
  sources: SourceChunk[];
}

@Injectable({ providedIn: 'root' })
export class RagService {
  private readonly http = inject(HttpClient);
  // Update the port to match your RagNotes.Api launchSettings.json
  private readonly baseUrl = 'http://localhost:5103/api/docs';

  ingestFile(file: File): Observable<IngestResponse> {
    const formData = new FormData();
    formData.append('file', file);
    return this.http.post<IngestResponse>(`${this.baseUrl}/ingest`, formData);
  }

  askQuestion(question: string): Observable<AskResponse> {
    return this.http.post<AskResponse>(`${this.baseUrl}/ask`, { question });
  }
}