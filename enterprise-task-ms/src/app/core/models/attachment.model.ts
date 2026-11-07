export interface Attachment {
  id: string;
  taskId: string;
  fileName: string;
  fileSize: number;
  contentType: string;
  uploadedBy: string | null;
  uploaderName: string | null;
  createdAt: string;
  status: 'legacy' | 'available';
  canDownload: boolean;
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
