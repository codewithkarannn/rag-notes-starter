import { Component, inject, signal } from '@angular/core';
import { IngestResponse,AskResponse, RagService } from './services/rag.service';
import { FormsModule } from '@angular/forms';
import { DecimalPipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';

@Component({
  selector: 'app-root',
  imports: [FormsModule, DecimalPipe],
  templateUrl: './app.html',
  styleUrl: './app.css'
})
export class App {
 private readonly ragService = inject(RagService);
  private readonly maxFileSizeBytes = 512 * 1024; // 512 KB

  selectedFile = signal<File | null>(null);
  isUploading = signal(false);
  ingestResult = signal<IngestResponse | null>(null);
  uploadError = signal<string | null>(null);

  questionText = '';
  isAsking = signal(false);
  askResult = signal<AskResponse | null>(null);
  askError = signal<string | null>(null);

  onFileSelected(event: Event): void {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0] ?? null;

    this.uploadError.set(null);
    this.ingestResult.set(null);

    if (!file) {
      this.selectedFile.set(null);
      return;
    }

    if (file.size > this.maxFileSizeBytes) {
      this.uploadError.set(`File is too large (${Math.round(file.size / 1024)} KB). Maximum allowed size is 512 KB.`);
      this.selectedFile.set(null);
      input.value = '';
      return;
    }

    this.selectedFile.set(file);
  }

  uploadFile(): void {
    const file = this.selectedFile();
    if (!file) return;

    this.isUploading.set(true);
    this.uploadError.set(null);

    this.ragService.ingestFile(file).subscribe({
      next: (res) => {
        this.ingestResult.set(res);
        this.isUploading.set(false);
      },
      error: (err: HttpErrorResponse) => {
        
        const backendMsg = typeof err.error === 'string' ? err.error : err.error?.message;
        this.uploadError.set(backendMsg || `Upload failed (${err.status}).`);
        this.isUploading.set(false);
      }
    });
  }

  submitQuestion(): void {
    const q = this.questionText.trim();
    if (!q) return;

    this.isAsking.set(true);
    this.askError.set(null);

    this.ragService.askQuestion(q).subscribe({
      next: (res) => {
        this.askResult.set(res);
        this.isAsking.set(false);
      },
      error: (err: HttpErrorResponse) => {
        if (err.status === 429) {
          const quotaMsg = err.error?.message ?? 'Rate limit or daily question quota reached. Please try again later.';
          this.askError.set(quotaMsg);
        } else {
          this.askError.set(`Request failed (${err.status}): ${err.message}`);
        }
        this.isAsking.set(false);
      }
    });
  }
}