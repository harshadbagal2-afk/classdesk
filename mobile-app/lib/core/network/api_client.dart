import 'dart:async';
import 'dart:io';
import 'package:dio/dio.dart';
import 'package:flutter/foundation.dart';
import '../../app/config.dart';
import '../models/auth_models.dart';
import '../storage/token_storage.dart';

/// User-friendly error parsed from ClassDesk's standard `ApiResponse<T>` envelope.
class ApiException implements Exception {
  const ApiException({
    required this.message,
    this.code = 'UNKNOWN_ERROR',
    this.statusCode,
  });

  final String message;
  final String code;
  final int? statusCode;

  @override
  String toString() => message;
}

/// Centralized Dio HTTP client with:
/// - Bearer access token injection
/// - Single-flight refresh token rotation (prevents concurrent 401 stampedes)
/// - Consistent `ApiResponse<T>` envelope parsing & actionable error mapping
class ApiClient {
  ApiClient({
    required TokenStorage tokenStorage,
    VoidCallback? onSessionExpired,
    VoidCallback? onModuleDisabled,
  })  : _tokenStorage = tokenStorage,
        _onSessionExpired = onSessionExpired,
        _onModuleDisabled = onModuleDisabled,
        dio = Dio(
          BaseOptions(
            baseUrl: AppConfig.apiBaseUrl,
            connectTimeout: AppConfig.connectTimeout,
            receiveTimeout: AppConfig.receiveTimeout,
            headers: const {'Content-Type': 'application/json'},
          ),
        ),
        _refreshDio = Dio(
          BaseOptions(
            baseUrl: AppConfig.apiBaseUrl,
            connectTimeout: AppConfig.connectTimeout,
            receiveTimeout: AppConfig.receiveTimeout,
            headers: const {'Content-Type': 'application/json'},
          ),
        ) {
    dio.interceptors.add(
      InterceptorsWrapper(
        onRequest: _onRequest,
        onError: _onError,
      ),
    );
  }

  final TokenStorage _tokenStorage;
  final VoidCallback? _onSessionExpired;

  /// The server refused a request because the feature is switched off for the institute
  /// (`MODULE_DISABLED`) — the app reloads the profile so that feature's tabs and cards go away.
  final VoidCallback? _onModuleDisabled;
  final Dio dio;
  final Dio _refreshDio;

  Completer<String?>? _refreshCompleter;

  static const _publicPaths = {
    '/auth/login',
    '/auth/refresh',
    '/auth/forgot-password',
    '/auth/reset-password',
    '/auth/logout',
  };

  Future<void> _onRequest(RequestOptions options, RequestInterceptorHandler handler) async {
    if (!_publicPaths.contains(options.path)) {
      final token = await _tokenStorage.readAccessToken();
      if (token != null && token.isNotEmpty) {
        options.headers['Authorization'] = 'Bearer $token';
      }
    }
    handler.next(options);
  }

  Future<void> _onError(DioException err, ErrorInterceptorHandler handler) async {
    final status = err.response?.statusCode;
    final path = err.requestOptions.path;
    final alreadyRetried = err.requestOptions.extra['_retried'] == true;

    if (status == 401 && !alreadyRetried && !_publicPaths.contains(path)) {
      final newToken = await _refreshSingleFlight();
      if (newToken != null && newToken.isNotEmpty) {
        final req = err.requestOptions;
        req.headers['Authorization'] = 'Bearer $newToken';
        req.extra['_retried'] = true;
        try {
          final response = await dio.fetch<dynamic>(req);
          handler.resolve(response);
          return;
        } on DioException catch (retryErr) {
          handler.next(retryErr);
          return;
        }
      }
      await _tokenStorage.clearSession();
      _onSessionExpired?.call();
    }

    handler.next(err);
  }

  Future<String?> _refreshSingleFlight() async {
    if (_refreshCompleter != null) return _refreshCompleter!.future;

    final completer = Completer<String?>();
    _refreshCompleter = completer;
    try {
      final refreshToken = await _tokenStorage.readRefreshToken();
      if (refreshToken == null || refreshToken.isEmpty) {
        completer.complete(null);
        return null;
      }
      final res = await _refreshDio.post<Map<String, dynamic>>(
        '/auth/refresh',
        data: {'refreshToken': refreshToken, 'deviceInfo': 'ClassDesk Flutter Mobile'},
      );
      final data = res.data?['data'] as Map<String, dynamic>?;
      if (data == null) {
        completer.complete(null);
        return null;
      }
      final tokens = AuthTokenResponse.fromJson(data);
      await _tokenStorage.saveTokens(
        accessToken: tokens.accessToken,
        refreshToken: tokens.refreshToken,
      );
      completer.complete(tokens.accessToken);
      return tokens.accessToken;
    } catch (_) {
      completer.complete(null);
      return null;
    } finally {
      _refreshCompleter = null;
    }
  }

  /// Executes a GET call and unwraps `ApiResponse<T>.data`.
  Future<T> getData<T>(
    String path, {
    Map<String, dynamic>? queryParameters,
    required T Function(dynamic json) parser,
  }) async {
    final Response<Map<String, dynamic>> res;
    try {
      res = await dio.get<Map<String, dynamic>>(path, queryParameters: queryParameters);
    } on DioException catch (e) {
      throw _mapDioError(e);
    }
    return _unwrap(res, parser);
  }

  /// Executes a POST call and unwraps `ApiResponse<T>.data`.
  Future<T> postData<T>(
    String path, {
    Object? data,
    required T Function(dynamic json) parser,
  }) async {
    final Response<Map<String, dynamic>> res;
    try {
      res = await dio.post<Map<String, dynamic>>(path, data: data);
    } on DioException catch (e) {
      throw _mapDioError(e);
    }
    return _unwrap(res, parser);
  }

  /// Executes a PUT call and unwraps `ApiResponse<T>.data`.
  Future<T> putData<T>(
    String path, {
    Object? data,
    required T Function(dynamic json) parser,
  }) async {
    final Response<Map<String, dynamic>> res;
    try {
      res = await dio.put<Map<String, dynamic>>(path, data: data);
    } on DioException catch (e) {
      throw _mapDioError(e);
    }
    return _unwrap(res, parser);
  }

  /// Executes a multipart/form-data POST upload and unwraps `ApiResponse<T>.data`.
  Future<T> postMultipart<T>(
    String path, {
    required FormData formData,
    required T Function(dynamic json) parser,
  }) async {
    final Response<Map<String, dynamic>> res;
    try {
      res = await dio.post<Map<String, dynamic>>(
        path,
        data: formData,
        options: Options(contentType: 'multipart/form-data'),
      );
    } on DioException catch (e) {
      throw _mapDioError(e);
    }
    return _unwrap(res, parser);
  }

  /// Downloads authenticated binary bytes (PDF report cards, fee receipts, attachments).
  Future<Uint8List> downloadBytes(
    String path, {
    Map<String, dynamic>? queryParameters,
  }) async {
    try {
      final res = await dio.get<List<int>>(
        path,
        queryParameters: queryParameters,
        options: Options(responseType: ResponseType.bytes),
      );
      final data = res.data;
      if (data == null || data.isEmpty) {
        throw ApiException(
          message: 'Downloaded file was empty.',
          statusCode: res.statusCode,
        );
      }
      return Uint8List.fromList(data);
    } on DioException catch (e) {
      throw _mapDioError(e);
    }
  }

  /// Executes a DELETE call; throws [ApiException] when the server reports a failure.
  Future<void> deleteData(String path) async {
    final Response<Map<String, dynamic>> res;
    try {
      res = await dio.delete<Map<String, dynamic>>(path);
    } on DioException catch (e) {
      throw _mapDioError(e);
    }
    final body = res.data;
    if (body != null && body['success'] == false) {
      throw _parseBodyError(body, res.statusCode);
    }
  }

  /// Multipart upload for large files (study videos up to 1 GB) with progress and cancel.
  ///
  /// [buildFormData] is a factory because a multipart body can only be streamed once: if the
  /// access token expired mid-way and the auth interceptor refreshed it, the form is rebuilt and
  /// sent one more time. No send timeout is applied (the base options set none) and the wait
  /// for the server's reply uses [receiveTimeout] for this request only.
  ///
  /// Throws [ApiException] with code `CANCELLED` after [CancelToken.cancel], `FILE_TOO_LARGE`
  /// for HTTP 413, otherwise the usual parsed server error.
  Future<T> postMultipartWithProgress<T>(
    String path, {
    required Future<FormData> Function() buildFormData,
    required T Function(dynamic json) parser,
    ProgressCallback? onSendProgress,
    CancelToken? cancelToken,
    Duration receiveTimeout = const Duration(minutes: 10),
  }) async {
    Future<Response<Map<String, dynamic>>> send() async => dio.post<Map<String, dynamic>>(
          path,
          data: await buildFormData(),
          cancelToken: cancelToken,
          onSendProgress: onSendProgress,
          options: Options(contentType: 'multipart/form-data', receiveTimeout: receiveTimeout),
        );

    Response<Map<String, dynamic>> res;
    try {
      try {
        res = await send();
      } on DioException catch (e) {
        // The interceptor refreshed the token but could not replay the already-finalized form.
        final replayFailed = e.error is StateError && !(cancelToken?.isCancelled ?? false);
        if (!replayFailed) rethrow;
        res = await send();
      }
    } on DioException catch (e) {
      if (e.type == DioExceptionType.cancel) {
        throw const ApiException(code: 'CANCELLED', message: 'Cancelled');
      }
      if (e.response?.statusCode == 413) {
        throw const ApiException(code: 'FILE_TOO_LARGE', message: 'This file is too large to upload.', statusCode: 413);
      }
      throw _mapDioError(e);
    }
    return _unwrap(res, parser);
  }

  Dio? _mediaDio;

  /// Plain client for signed media links: they carry their own signature, so no auth header,
  /// no token refresh and no base URL.
  Dio get _media => _mediaDio ??= Dio(
        BaseOptions(
          connectTimeout: AppConfig.connectTimeout,
          receiveTimeout: const Duration(minutes: 1),
        ),
      );

  /// Downloads a signed media URL (`/media/...`) to [savePath], resuming an existing partial
  /// file with an HTTP Range request. The partial file is kept on errors so a retry can resume.
  ///
  /// [onProgress] reports total bytes on disk and the full size (-1 when unknown).
  /// Throws [ApiException]: `LINK_EXPIRED` (403/410 — request a new link), `CANCELLED`,
  /// `NOT_FOUND`, `STORAGE_ERROR`, or the usual network errors.
  Future<void> downloadSignedFile(
    String url,
    String savePath, {
    void Function(int received, int total)? onProgress,
    CancelToken? cancelToken,
  }) async {
    final partial = File(savePath);
    var offset = await partial.exists() ? await partial.length() : 0;
    try {
      await _media.download(
        url,
        (Headers headers) {
          // The server ignored the Range header and is sending the whole file: start over.
          if (offset > 0 && headers.value('content-range') == null) {
            if (partial.existsSync()) partial.deleteSync();
            offset = 0;
          }
          return savePath;
        },
        cancelToken: cancelToken,
        deleteOnError: false,
        fileAccessMode: FileAccessMode.append,
        options: Options(
          headers: {
            'accept-encoding': 'identity',
            if (offset > 0) 'range': 'bytes=$offset-',
          },
        ),
        onReceiveProgress: (received, total) =>
            onProgress?.call(offset + received, total > 0 ? offset + total : -1),
      );
    } on DioException catch (e) {
      if (e.response?.statusCode == 416 && offset > 0) {
        // The partial file no longer matches the server copy; download it again from the start.
        if (await partial.exists()) await partial.delete();
        return downloadSignedFile(url, savePath, onProgress: onProgress, cancelToken: cancelToken);
      }
      throw _mapTransferError(e);
    }
  }

  ApiException _mapTransferError(DioException e) {
    if (e.type == DioExceptionType.cancel) {
      return const ApiException(code: 'CANCELLED', message: 'Cancelled');
    }
    if (e.error is FileSystemException) {
      return const ApiException(
        code: 'STORAGE_ERROR',
        message: 'Could not save the file. Check free space on your phone.',
      );
    }
    final status = e.response?.statusCode;
    if (status == 403 || status == 410) {
      return ApiException(code: 'LINK_EXPIRED', message: 'This link has expired.', statusCode: status);
    }
    if (status == 404) {
      return const ApiException(code: 'NOT_FOUND', message: 'This file is no longer available.', statusCode: 404);
    }
    return _mapDioError(e);
  }

  T _unwrap<T>(Response<Map<String, dynamic>> res, T Function(dynamic json) parser) {
    final body = res.data;
    if (body == null) {
      throw ApiException(
        message: 'Empty response received from server.',
        statusCode: res.statusCode,
      );
    }
    if (body['success'] == false) {
      throw _parseBodyError(body, res.statusCode);
    }
    return parser(body['data']);
  }

  ApiException _mapDioError(DioException e) {
    final body = e.response?.data;
    if (body is Map<String, dynamic>) {
      return _parseBodyError(body, e.response?.statusCode);
    }
    if (e.type == DioExceptionType.connectionError) {
      // The address helps developers; users get a plain, translatable message.
      debugPrint('ClassDesk API unreachable at ${AppConfig.apiBaseUrl}: ${e.message}');
    }
    return switch (e.type) {
      DioExceptionType.connectionTimeout ||
      DioExceptionType.sendTimeout ||
      DioExceptionType.receiveTimeout =>
        const ApiException(
          code: 'TIMEOUT',
          message: 'Server took too long to respond. Check your internet and try again.',
        ),
      DioExceptionType.connectionError => const ApiException(
          code: 'NETWORK_UNAVAILABLE',
          message: 'Could not connect to ClassDesk. Check your internet and try again.',
        ),
      _ => ApiException(
          code: 'HTTP_${e.response?.statusCode ?? 0}',
          message: 'Request failed. Please try again in a moment.',
          statusCode: e.response?.statusCode,
        ),
    };
  }

  ApiException _parseBodyError(Map<String, dynamic> body, int? statusCode) {
    final errors = body['errors'];
    String code = 'API_ERROR';
    String message = body['message'] as String? ?? 'Something went wrong.';
    if (errors is List && errors.isNotEmpty && errors.first is Map<String, dynamic>) {
      final first = errors.first as Map<String, dynamic>;
      code = first['code'] as String? ?? code;
      message = first['message'] as String? ?? message;
    }
    // Every server error passes through here, so this is the one place to notice a switched-off feature.
    if (code == 'MODULE_DISABLED') _onModuleDisabled?.call();
    return ApiException(code: code, message: message, statusCode: statusCode);
  }
}
