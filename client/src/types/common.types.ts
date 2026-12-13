export interface ApiResponse<T> {
  isSuccess: boolean;
  data?: T;
  error?: string;
  message?: string;
}

export interface PaginatedResponse<T> {
  items: T[];
  pageIndex: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
  hasPreviousPage: boolean;
  hasNextPage: boolean;
}

export interface PaginatedRequest {
  pageIndex?: number;
  pageSize?: number;
  searchTerm?: string;
  orderBy?: string;
  sortDirection?: 'asc' | 'desc';
}
