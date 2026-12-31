/** The part of the address that says what a file belongs to. */
export type AttachmentOwnerKind = 'tasks' | 'inter-department-requests';
// What the server accepts; it checks again, content included.
export const ATTACHMENT_EXTENSIONS = ['.pdf', '.png', '.jpg', '.jpeg', '.txt'];
export const ATTACHMENT_MAX_BYTES = 10 * 1024 * 1024;

export interface Attachment {
  id: string;
  taskId: string | null;
  requestId?: string | null;
  fileName: string;
  fileSize: number;
  contentType: string;
  uploadedBy: string | null;
  uploaderName: string | null;
  createdAt: string;
  status: 'legacy' | 'available';
  canDownload: boolean;
  canDelete: boolean;
}
export interface AttachmentPage {
  items: Attachment[];
  total: number;
  page: number;
  pageSize: number;
  canUpload: boolean;
  canDelete: boolean;
  maxBytes: number;
  allowedExtensions: string[];
}
