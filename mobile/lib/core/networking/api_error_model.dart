import 'package:json_annotation/json_annotation.dart';

part 'api_error_model.g.dart';

@JsonSerializable()
class ApiErrorModel {
  final bool? success;
  final int? statusCode;
  @JsonKey(fromJson: _codeFromJson)
  final String? code;
  final String? message;
  final Map<String, List<String>>? errors;
  final String? traceId;

  const ApiErrorModel({
    this.success,
    this.statusCode,
    this.code,
    this.message,
    this.errors,
    this.traceId,
  });

  factory ApiErrorModel.fromJson(Map<String, dynamic> json) =>
      _$ApiErrorModelFromJson(json);

  Map<String, dynamic> toJson() => _$ApiErrorModelToJson(this);

  static String? _codeFromJson(Object? value) => value?.toString();
}
