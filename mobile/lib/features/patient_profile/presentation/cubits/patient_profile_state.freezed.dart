// GENERATED CODE - DO NOT MODIFY BY HAND
// coverage:ignore-file
// ignore_for_file: type=lint
// ignore_for_file: unused_element, deprecated_member_use, deprecated_member_use_from_same_package, use_function_type_syntax_for_parameters, unnecessary_const, avoid_init_to_null, invalid_override_different_default_values_named, prefer_expression_function_bodies, annotate_overrides, invalid_annotation_target, unnecessary_question_mark

part of 'patient_profile_state.dart';

// **************************************************************************
// FreezedGenerator
// **************************************************************************

// dart format off
T _$identity<T>(T value) => value;
/// @nodoc
mixin _$PatientProfileState {





@override
bool operator ==(Object other) {
  return identical(this, other) || (other.runtimeType == runtimeType&&other is PatientProfileState);
}


@override
int get hashCode => runtimeType.hashCode;

@override
String toString() {
  return 'PatientProfileState()';
}


}

/// @nodoc
class $PatientProfileStateCopyWith<$Res>  {
$PatientProfileStateCopyWith(PatientProfileState _, $Res Function(PatientProfileState) __);
}


/// Adds pattern-matching-related methods to [PatientProfileState].
extension PatientProfileStatePatterns on PatientProfileState {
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

@optionalTypeArgs TResult maybeMap<TResult extends Object?>({TResult Function( PatientProfileInitial value)?  initial,TResult Function( PatientProfileLoading value)?  loading,TResult Function( PatientProfileSuccess value)?  success,TResult Function( PatientProfileFailure value)?  failure,required TResult orElse(),}){
final _that = this;
switch (_that) {
case PatientProfileInitial() when initial != null:
return initial(_that);case PatientProfileLoading() when loading != null:
return loading(_that);case PatientProfileSuccess() when success != null:
return success(_that);case PatientProfileFailure() when failure != null:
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

@optionalTypeArgs TResult map<TResult extends Object?>({required TResult Function( PatientProfileInitial value)  initial,required TResult Function( PatientProfileLoading value)  loading,required TResult Function( PatientProfileSuccess value)  success,required TResult Function( PatientProfileFailure value)  failure,}){
final _that = this;
switch (_that) {
case PatientProfileInitial():
return initial(_that);case PatientProfileLoading():
return loading(_that);case PatientProfileSuccess():
return success(_that);case PatientProfileFailure():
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

@optionalTypeArgs TResult? mapOrNull<TResult extends Object?>({TResult? Function( PatientProfileInitial value)?  initial,TResult? Function( PatientProfileLoading value)?  loading,TResult? Function( PatientProfileSuccess value)?  success,TResult? Function( PatientProfileFailure value)?  failure,}){
final _that = this;
switch (_that) {
case PatientProfileInitial() when initial != null:
return initial(_that);case PatientProfileLoading() when loading != null:
return loading(_that);case PatientProfileSuccess() when success != null:
return success(_that);case PatientProfileFailure() when failure != null:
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

@optionalTypeArgs TResult maybeWhen<TResult extends Object?>({TResult Function()?  initial,TResult Function()?  loading,TResult Function( PatientClinicalProfileEntity profile,  bool isUpdating,  String? updateError,  Map<String, List<String>>? updateFieldErrors)?  success,TResult Function( String error)?  failure,required TResult orElse(),}) {final _that = this;
switch (_that) {
case PatientProfileInitial() when initial != null:
return initial();case PatientProfileLoading() when loading != null:
return loading();case PatientProfileSuccess() when success != null:
return success(_that.profile,_that.isUpdating,_that.updateError,_that.updateFieldErrors);case PatientProfileFailure() when failure != null:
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

@optionalTypeArgs TResult when<TResult extends Object?>({required TResult Function()  initial,required TResult Function()  loading,required TResult Function( PatientClinicalProfileEntity profile,  bool isUpdating,  String? updateError,  Map<String, List<String>>? updateFieldErrors)  success,required TResult Function( String error)  failure,}) {final _that = this;
switch (_that) {
case PatientProfileInitial():
return initial();case PatientProfileLoading():
return loading();case PatientProfileSuccess():
return success(_that.profile,_that.isUpdating,_that.updateError,_that.updateFieldErrors);case PatientProfileFailure():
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

@optionalTypeArgs TResult? whenOrNull<TResult extends Object?>({TResult? Function()?  initial,TResult? Function()?  loading,TResult? Function( PatientClinicalProfileEntity profile,  bool isUpdating,  String? updateError,  Map<String, List<String>>? updateFieldErrors)?  success,TResult? Function( String error)?  failure,}) {final _that = this;
switch (_that) {
case PatientProfileInitial() when initial != null:
return initial();case PatientProfileLoading() when loading != null:
return loading();case PatientProfileSuccess() when success != null:
return success(_that.profile,_that.isUpdating,_that.updateError,_that.updateFieldErrors);case PatientProfileFailure() when failure != null:
return failure(_that.error);case _:
  return null;

}
}

}

/// @nodoc


class PatientProfileInitial implements PatientProfileState {
  const PatientProfileInitial();
  






@override
bool operator ==(Object other) {
  return identical(this, other) || (other.runtimeType == runtimeType&&other is PatientProfileInitial);
}


@override
int get hashCode => runtimeType.hashCode;

@override
String toString() {
  return 'PatientProfileState.initial()';
}


}




/// @nodoc


class PatientProfileLoading implements PatientProfileState {
  const PatientProfileLoading();
  






@override
bool operator ==(Object other) {
  return identical(this, other) || (other.runtimeType == runtimeType&&other is PatientProfileLoading);
}


@override
int get hashCode => runtimeType.hashCode;

@override
String toString() {
  return 'PatientProfileState.loading()';
}


}




/// @nodoc


class PatientProfileSuccess implements PatientProfileState {
  const PatientProfileSuccess(this.profile, {this.isUpdating = false, this.updateError, final  Map<String, List<String>>? updateFieldErrors}): _updateFieldErrors = updateFieldErrors;
  

 final  PatientClinicalProfileEntity profile;
@JsonKey() final  bool isUpdating;
 final  String? updateError;
 final  Map<String, List<String>>? _updateFieldErrors;
 Map<String, List<String>>? get updateFieldErrors {
  final value = _updateFieldErrors;
  if (value == null) return null;
  if (_updateFieldErrors is EqualUnmodifiableMapView) return _updateFieldErrors;
  // ignore: implicit_dynamic_type
  return EqualUnmodifiableMapView(value);
}


/// Create a copy of PatientProfileState
/// with the given fields replaced by the non-null parameter values.
@JsonKey(includeFromJson: false, includeToJson: false)
@pragma('vm:prefer-inline')
$PatientProfileSuccessCopyWith<PatientProfileSuccess> get copyWith => _$PatientProfileSuccessCopyWithImpl<PatientProfileSuccess>(this, _$identity);



@override
bool operator ==(Object other) {
  return identical(this, other) || (other.runtimeType == runtimeType&&other is PatientProfileSuccess&&(identical(other.profile, profile) || other.profile == profile)&&(identical(other.isUpdating, isUpdating) || other.isUpdating == isUpdating)&&(identical(other.updateError, updateError) || other.updateError == updateError)&&const DeepCollectionEquality().equals(other._updateFieldErrors, _updateFieldErrors));
}


@override
int get hashCode => Object.hash(runtimeType,profile,isUpdating,updateError,const DeepCollectionEquality().hash(_updateFieldErrors));

@override
String toString() {
  return 'PatientProfileState.success(profile: $profile, isUpdating: $isUpdating, updateError: $updateError, updateFieldErrors: $updateFieldErrors)';
}


}

/// @nodoc
abstract mixin class $PatientProfileSuccessCopyWith<$Res> implements $PatientProfileStateCopyWith<$Res> {
  factory $PatientProfileSuccessCopyWith(PatientProfileSuccess value, $Res Function(PatientProfileSuccess) _then) = _$PatientProfileSuccessCopyWithImpl;
@useResult
$Res call({
 PatientClinicalProfileEntity profile, bool isUpdating, String? updateError, Map<String, List<String>>? updateFieldErrors
});




}
/// @nodoc
class _$PatientProfileSuccessCopyWithImpl<$Res>
    implements $PatientProfileSuccessCopyWith<$Res> {
  _$PatientProfileSuccessCopyWithImpl(this._self, this._then);

  final PatientProfileSuccess _self;
  final $Res Function(PatientProfileSuccess) _then;

/// Create a copy of PatientProfileState
/// with the given fields replaced by the non-null parameter values.
@pragma('vm:prefer-inline') $Res call({Object? profile = null,Object? isUpdating = null,Object? updateError = freezed,Object? updateFieldErrors = freezed,}) {
  return _then(PatientProfileSuccess(
null == profile ? _self.profile : profile // ignore: cast_nullable_to_non_nullable
as PatientClinicalProfileEntity,isUpdating: null == isUpdating ? _self.isUpdating : isUpdating // ignore: cast_nullable_to_non_nullable
as bool,updateError: freezed == updateError ? _self.updateError : updateError // ignore: cast_nullable_to_non_nullable
as String?,updateFieldErrors: freezed == updateFieldErrors ? _self._updateFieldErrors : updateFieldErrors // ignore: cast_nullable_to_non_nullable
as Map<String, List<String>>?,
  ));
}


}

/// @nodoc


class PatientProfileFailure implements PatientProfileState {
  const PatientProfileFailure(this.error);
  

 final  String error;

/// Create a copy of PatientProfileState
/// with the given fields replaced by the non-null parameter values.
@JsonKey(includeFromJson: false, includeToJson: false)
@pragma('vm:prefer-inline')
$PatientProfileFailureCopyWith<PatientProfileFailure> get copyWith => _$PatientProfileFailureCopyWithImpl<PatientProfileFailure>(this, _$identity);



@override
bool operator ==(Object other) {
  return identical(this, other) || (other.runtimeType == runtimeType&&other is PatientProfileFailure&&(identical(other.error, error) || other.error == error));
}


@override
int get hashCode => Object.hash(runtimeType,error);

@override
String toString() {
  return 'PatientProfileState.failure(error: $error)';
}


}

/// @nodoc
abstract mixin class $PatientProfileFailureCopyWith<$Res> implements $PatientProfileStateCopyWith<$Res> {
  factory $PatientProfileFailureCopyWith(PatientProfileFailure value, $Res Function(PatientProfileFailure) _then) = _$PatientProfileFailureCopyWithImpl;
@useResult
$Res call({
 String error
});




}
/// @nodoc
class _$PatientProfileFailureCopyWithImpl<$Res>
    implements $PatientProfileFailureCopyWith<$Res> {
  _$PatientProfileFailureCopyWithImpl(this._self, this._then);

  final PatientProfileFailure _self;
  final $Res Function(PatientProfileFailure) _then;

/// Create a copy of PatientProfileState
/// with the given fields replaced by the non-null parameter values.
@pragma('vm:prefer-inline') $Res call({Object? error = null,}) {
  return _then(PatientProfileFailure(
null == error ? _self.error : error // ignore: cast_nullable_to_non_nullable
as String,
  ));
}


}

// dart format on
