// GENERATED CODE - DO NOT MODIFY BY HAND
// coverage:ignore-file
// ignore_for_file: type=lint
// ignore_for_file: unused_element, deprecated_member_use, deprecated_member_use_from_same_package, use_function_type_syntax_for_parameters, unnecessary_const, avoid_init_to_null, invalid_override_different_default_values_named, prefer_expression_function_bodies, annotate_overrides, invalid_annotation_target, unnecessary_question_mark

part of 'consultation_details_state.dart';

// **************************************************************************
// FreezedGenerator
// **************************************************************************

// dart format off
T _$identity<T>(T value) => value;
/// @nodoc
mixin _$ConsultationDetailsState {





@override
bool operator ==(Object other) {
  return identical(this, other) || (other.runtimeType == runtimeType&&other is ConsultationDetailsState);
}


@override
int get hashCode => runtimeType.hashCode;

@override
String toString() {
  return 'ConsultationDetailsState()';
}


}

/// @nodoc
class $ConsultationDetailsStateCopyWith<$Res>  {
$ConsultationDetailsStateCopyWith(ConsultationDetailsState _, $Res Function(ConsultationDetailsState) __);
}


/// Adds pattern-matching-related methods to [ConsultationDetailsState].
extension ConsultationDetailsStatePatterns on ConsultationDetailsState {
/// A variant of `map` that fallback to returning `orElse`.
///
/// It is equivalent to doing:
/// ```dart
/// switch (sealedClass) {
///   case final Subclass value:
///     return ...;
///   case _:
///     return orElse();
/// }
/// ```

@optionalTypeArgs TResult maybeMap<TResult extends Object?>({TResult Function( ConsultationDetailsInitial value)?  initial,TResult Function( ConsultationDetailsLoading value)?  loading,TResult Function( ConsultationDetailsSuccess value)?  success,TResult Function( ConsultationDetailsFailure value)?  failure,required TResult orElse(),}){
final _that = this;
switch (_that) {
case ConsultationDetailsInitial() when initial != null:
return initial(_that);case ConsultationDetailsLoading() when loading != null:
return loading(_that);case ConsultationDetailsSuccess() when success != null:
return success(_that);case ConsultationDetailsFailure() when failure != null:
return failure(_that);case _:
  return orElse();

}
}
/// A `switch`-like method, using callbacks.
///
/// Callbacks receives the raw object, upcasted.
/// It is equivalent to doing:
/// ```dart
/// switch (sealedClass) {
///   case final Subclass value:
///     return ...;
///   case final Subclass2 value:
///     return ...;
/// }
/// ```

@optionalTypeArgs TResult map<TResult extends Object?>({required TResult Function( ConsultationDetailsInitial value)  initial,required TResult Function( ConsultationDetailsLoading value)  loading,required TResult Function( ConsultationDetailsSuccess value)  success,required TResult Function( ConsultationDetailsFailure value)  failure,}){
final _that = this;
switch (_that) {
case ConsultationDetailsInitial():
return initial(_that);case ConsultationDetailsLoading():
return loading(_that);case ConsultationDetailsSuccess():
return success(_that);case ConsultationDetailsFailure():
return failure(_that);case _:
  throw StateError('Unexpected subclass');

}
}
/// A variant of `map` that fallback to returning `null`.
///
/// It is equivalent to doing:
/// ```dart
/// switch (sealedClass) {
///   case final Subclass value:
///     return ...;
///   case _:
///     return null;
/// }
/// ```

@optionalTypeArgs TResult? mapOrNull<TResult extends Object?>({TResult? Function( ConsultationDetailsInitial value)?  initial,TResult? Function( ConsultationDetailsLoading value)?  loading,TResult? Function( ConsultationDetailsSuccess value)?  success,TResult? Function( ConsultationDetailsFailure value)?  failure,}){
final _that = this;
switch (_that) {
case ConsultationDetailsInitial() when initial != null:
return initial(_that);case ConsultationDetailsLoading() when loading != null:
return loading(_that);case ConsultationDetailsSuccess() when success != null:
return success(_that);case ConsultationDetailsFailure() when failure != null:
return failure(_that);case _:
  return null;

}
}
/// A variant of `when` that fallback to an `orElse` callback.
///
/// It is equivalent to doing:
/// ```dart
/// switch (sealedClass) {
///   case Subclass(:final field):
///     return ...;
///   case _:
///     return orElse();
/// }
/// ```

@optionalTypeArgs TResult maybeWhen<TResult extends Object?>({TResult Function()?  initial,TResult Function()?  loading,TResult Function( ConsultationDetailsEntity details,  String? refreshError)?  success,TResult Function( String error)?  failure,required TResult orElse(),}) {final _that = this;
switch (_that) {
case ConsultationDetailsInitial() when initial != null:
return initial();case ConsultationDetailsLoading() when loading != null:
return loading();case ConsultationDetailsSuccess() when success != null:
return success(_that.details,_that.refreshError);case ConsultationDetailsFailure() when failure != null:
return failure(_that.error);case _:
  return orElse();

}
}
/// A `switch`-like method, using callbacks.
///
/// As opposed to `map`, this offers destructuring.
/// It is equivalent to doing:
/// ```dart
/// switch (sealedClass) {
///   case Subclass(:final field):
///     return ...;
///   case Subclass2(:final field2):
///     return ...;
/// }
/// ```

@optionalTypeArgs TResult when<TResult extends Object?>({required TResult Function()  initial,required TResult Function()  loading,required TResult Function( ConsultationDetailsEntity details,  String? refreshError)  success,required TResult Function( String error)  failure,}) {final _that = this;
switch (_that) {
case ConsultationDetailsInitial():
return initial();case ConsultationDetailsLoading():
return loading();case ConsultationDetailsSuccess():
return success(_that.details,_that.refreshError);case ConsultationDetailsFailure():
return failure(_that.error);case _:
  throw StateError('Unexpected subclass');

}
}
/// A variant of `when` that fallback to returning `null`
///
/// It is equivalent to doing:
/// ```dart
/// switch (sealedClass) {
///   case Subclass(:final field):
///     return ...;
///   case _:
///     return null;
/// }
/// ```

@optionalTypeArgs TResult? whenOrNull<TResult extends Object?>({TResult? Function()?  initial,TResult? Function()?  loading,TResult? Function( ConsultationDetailsEntity details,  String? refreshError)?  success,TResult? Function( String error)?  failure,}) {final _that = this;
switch (_that) {
case ConsultationDetailsInitial() when initial != null:
return initial();case ConsultationDetailsLoading() when loading != null:
return loading();case ConsultationDetailsSuccess() when success != null:
return success(_that.details,_that.refreshError);case ConsultationDetailsFailure() when failure != null:
return failure(_that.error);case _:
  return null;

}
}

}

/// @nodoc


class ConsultationDetailsInitial implements ConsultationDetailsState {
  const ConsultationDetailsInitial();
  






@override
bool operator ==(Object other) {
  return identical(this, other) || (other.runtimeType == runtimeType&&other is ConsultationDetailsInitial);
}


@override
int get hashCode => runtimeType.hashCode;

@override
String toString() {
  return 'ConsultationDetailsState.initial()';
}


}




/// @nodoc


class ConsultationDetailsLoading implements ConsultationDetailsState {
  const ConsultationDetailsLoading();
  






@override
bool operator ==(Object other) {
  return identical(this, other) || (other.runtimeType == runtimeType&&other is ConsultationDetailsLoading);
}


@override
int get hashCode => runtimeType.hashCode;

@override
String toString() {
  return 'ConsultationDetailsState.loading()';
}


}




/// @nodoc


class ConsultationDetailsSuccess implements ConsultationDetailsState {
  const ConsultationDetailsSuccess({required this.details, this.refreshError});
  

 final  ConsultationDetailsEntity details;
 final  String? refreshError;

/// Create a copy of ConsultationDetailsState
/// with the given fields replaced by the non-null parameter values.
@JsonKey(includeFromJson: false, includeToJson: false)
@pragma('vm:prefer-inline')
$ConsultationDetailsSuccessCopyWith<ConsultationDetailsSuccess> get copyWith => _$ConsultationDetailsSuccessCopyWithImpl<ConsultationDetailsSuccess>(this, _$identity);



@override
bool operator ==(Object other) {
  return identical(this, other) || (other.runtimeType == runtimeType&&other is ConsultationDetailsSuccess&&(identical(other.details, details) || other.details == details)&&(identical(other.refreshError, refreshError) || other.refreshError == refreshError));
}


@override
int get hashCode => Object.hash(runtimeType,details,refreshError);

@override
String toString() {
  return 'ConsultationDetailsState.success(details: $details, refreshError: $refreshError)';
}


}

/// @nodoc
abstract mixin class $ConsultationDetailsSuccessCopyWith<$Res> implements $ConsultationDetailsStateCopyWith<$Res> {
  factory $ConsultationDetailsSuccessCopyWith(ConsultationDetailsSuccess value, $Res Function(ConsultationDetailsSuccess) _then) = _$ConsultationDetailsSuccessCopyWithImpl;
@useResult
$Res call({
 ConsultationDetailsEntity details, String? refreshError
});




}
/// @nodoc
class _$ConsultationDetailsSuccessCopyWithImpl<$Res>
    implements $ConsultationDetailsSuccessCopyWith<$Res> {
  _$ConsultationDetailsSuccessCopyWithImpl(this._self, this._then);

  final ConsultationDetailsSuccess _self;
  final $Res Function(ConsultationDetailsSuccess) _then;

/// Create a copy of ConsultationDetailsState
/// with the given fields replaced by the non-null parameter values.
@pragma('vm:prefer-inline') $Res call({Object? details = null,Object? refreshError = freezed,}) {
  return _then(ConsultationDetailsSuccess(
details: null == details ? _self.details : details // ignore: cast_nullable_to_non_nullable
as ConsultationDetailsEntity,refreshError: freezed == refreshError ? _self.refreshError : refreshError // ignore: cast_nullable_to_non_nullable
as String?,
  ));
}


}

/// @nodoc


class ConsultationDetailsFailure implements ConsultationDetailsState {
  const ConsultationDetailsFailure(this.error);
  

 final  String error;

/// Create a copy of ConsultationDetailsState
/// with the given fields replaced by the non-null parameter values.
@JsonKey(includeFromJson: false, includeToJson: false)
@pragma('vm:prefer-inline')
$ConsultationDetailsFailureCopyWith<ConsultationDetailsFailure> get copyWith => _$ConsultationDetailsFailureCopyWithImpl<ConsultationDetailsFailure>(this, _$identity);



@override
bool operator ==(Object other) {
  return identical(this, other) || (other.runtimeType == runtimeType&&other is ConsultationDetailsFailure&&(identical(other.error, error) || other.error == error));
}


@override
int get hashCode => Object.hash(runtimeType,error);

@override
String toString() {
  return 'ConsultationDetailsState.failure(error: $error)';
}


}

/// @nodoc
abstract mixin class $ConsultationDetailsFailureCopyWith<$Res> implements $ConsultationDetailsStateCopyWith<$Res> {
  factory $ConsultationDetailsFailureCopyWith(ConsultationDetailsFailure value, $Res Function(ConsultationDetailsFailure) _then) = _$ConsultationDetailsFailureCopyWithImpl;
@useResult
$Res call({
 String error
});




}
/// @nodoc
class _$ConsultationDetailsFailureCopyWithImpl<$Res>
    implements $ConsultationDetailsFailureCopyWith<$Res> {
  _$ConsultationDetailsFailureCopyWithImpl(this._self, this._then);

  final ConsultationDetailsFailure _self;
  final $Res Function(ConsultationDetailsFailure) _then;

/// Create a copy of ConsultationDetailsState
/// with the given fields replaced by the non-null parameter values.
@pragma('vm:prefer-inline') $Res call({Object? error = null,}) {
  return _then(ConsultationDetailsFailure(
null == error ? _self.error : error // ignore: cast_nullable_to_non_nullable
as String,
  ));
}


}

// dart format on
