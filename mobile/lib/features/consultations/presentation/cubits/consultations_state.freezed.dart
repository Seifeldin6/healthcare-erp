// GENERATED CODE - DO NOT MODIFY BY HAND
// coverage:ignore-file
// ignore_for_file: type=lint
// ignore_for_file: unused_element, deprecated_member_use, deprecated_member_use_from_same_package, use_function_type_syntax_for_parameters, unnecessary_const, avoid_init_to_null, invalid_override_different_default_values_named, prefer_expression_function_bodies, annotate_overrides, invalid_annotation_target, unnecessary_question_mark

part of 'consultations_state.dart';

// **************************************************************************
// FreezedGenerator
// **************************************************************************

// dart format off
T _$identity<T>(T value) => value;
/// @nodoc
mixin _$ConsultationsState {





@override
bool operator ==(Object other) {
  return identical(this, other) || (other.runtimeType == runtimeType&&other is ConsultationsState);
}


@override
int get hashCode => runtimeType.hashCode;

@override
String toString() {
  return 'ConsultationsState()';
}


}

/// @nodoc
class $ConsultationsStateCopyWith<$Res>  {
$ConsultationsStateCopyWith(ConsultationsState _, $Res Function(ConsultationsState) __);
}


/// Adds pattern-matching-related methods to [ConsultationsState].
extension ConsultationsStatePatterns on ConsultationsState {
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

@optionalTypeArgs TResult maybeMap<TResult extends Object?>({TResult Function( ConsultationsInitial value)?  initial,TResult Function( ConsultationsLoading value)?  loading,TResult Function( ConsultationsSuccess value)?  success,TResult Function( ConsultationsFailure value)?  failure,required TResult orElse(),}){
final _that = this;
switch (_that) {
case ConsultationsInitial() when initial != null:
return initial(_that);case ConsultationsLoading() when loading != null:
return loading(_that);case ConsultationsSuccess() when success != null:
return success(_that);case ConsultationsFailure() when failure != null:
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

@optionalTypeArgs TResult map<TResult extends Object?>({required TResult Function( ConsultationsInitial value)  initial,required TResult Function( ConsultationsLoading value)  loading,required TResult Function( ConsultationsSuccess value)  success,required TResult Function( ConsultationsFailure value)  failure,}){
final _that = this;
switch (_that) {
case ConsultationsInitial():
return initial(_that);case ConsultationsLoading():
return loading(_that);case ConsultationsSuccess():
return success(_that);case ConsultationsFailure():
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

@optionalTypeArgs TResult? mapOrNull<TResult extends Object?>({TResult? Function( ConsultationsInitial value)?  initial,TResult? Function( ConsultationsLoading value)?  loading,TResult? Function( ConsultationsSuccess value)?  success,TResult? Function( ConsultationsFailure value)?  failure,}){
final _that = this;
switch (_that) {
case ConsultationsInitial() when initial != null:
return initial(_that);case ConsultationsLoading() when loading != null:
return loading(_that);case ConsultationsSuccess() when success != null:
return success(_that);case ConsultationsFailure() when failure != null:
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

@optionalTypeArgs TResult maybeWhen<TResult extends Object?>({TResult Function()?  initial,TResult Function()?  loading,TResult Function( List<ConsultationEntity> items,  ConsultationFilter filter,  int pageNumber,  bool hasNextPage,  bool isLoadingMore,  String? loadMoreError,  String? refreshError)?  success,TResult Function( String error)?  failure,required TResult orElse(),}) {final _that = this;
switch (_that) {
case ConsultationsInitial() when initial != null:
return initial();case ConsultationsLoading() when loading != null:
return loading();case ConsultationsSuccess() when success != null:
return success(_that.items,_that.filter,_that.pageNumber,_that.hasNextPage,_that.isLoadingMore,_that.loadMoreError,_that.refreshError);case ConsultationsFailure() when failure != null:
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

@optionalTypeArgs TResult when<TResult extends Object?>({required TResult Function()  initial,required TResult Function()  loading,required TResult Function( List<ConsultationEntity> items,  ConsultationFilter filter,  int pageNumber,  bool hasNextPage,  bool isLoadingMore,  String? loadMoreError,  String? refreshError)  success,required TResult Function( String error)  failure,}) {final _that = this;
switch (_that) {
case ConsultationsInitial():
return initial();case ConsultationsLoading():
return loading();case ConsultationsSuccess():
return success(_that.items,_that.filter,_that.pageNumber,_that.hasNextPage,_that.isLoadingMore,_that.loadMoreError,_that.refreshError);case ConsultationsFailure():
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

@optionalTypeArgs TResult? whenOrNull<TResult extends Object?>({TResult? Function()?  initial,TResult? Function()?  loading,TResult? Function( List<ConsultationEntity> items,  ConsultationFilter filter,  int pageNumber,  bool hasNextPage,  bool isLoadingMore,  String? loadMoreError,  String? refreshError)?  success,TResult? Function( String error)?  failure,}) {final _that = this;
switch (_that) {
case ConsultationsInitial() when initial != null:
return initial();case ConsultationsLoading() when loading != null:
return loading();case ConsultationsSuccess() when success != null:
return success(_that.items,_that.filter,_that.pageNumber,_that.hasNextPage,_that.isLoadingMore,_that.loadMoreError,_that.refreshError);case ConsultationsFailure() when failure != null:
return failure(_that.error);case _:
  return null;

}
}

}

/// @nodoc


class ConsultationsInitial implements ConsultationsState {
  const ConsultationsInitial();
  






@override
bool operator ==(Object other) {
  return identical(this, other) || (other.runtimeType == runtimeType&&other is ConsultationsInitial);
}


@override
int get hashCode => runtimeType.hashCode;

@override
String toString() {
  return 'ConsultationsState.initial()';
}


}




/// @nodoc


class ConsultationsLoading implements ConsultationsState {
  const ConsultationsLoading();
  






@override
bool operator ==(Object other) {
  return identical(this, other) || (other.runtimeType == runtimeType&&other is ConsultationsLoading);
}


@override
int get hashCode => runtimeType.hashCode;

@override
String toString() {
  return 'ConsultationsState.loading()';
}


}




/// @nodoc


class ConsultationsSuccess implements ConsultationsState {
  const ConsultationsSuccess({required final  List<ConsultationEntity> items, required this.filter, required this.pageNumber, required this.hasNextPage, this.isLoadingMore = false, this.loadMoreError, this.refreshError}): _items = items;
  

 final  List<ConsultationEntity> _items;
 List<ConsultationEntity> get items {
  if (_items is EqualUnmodifiableListView) return _items;
  // ignore: implicit_dynamic_type
  return EqualUnmodifiableListView(_items);
}

 final  ConsultationFilter filter;
 final  int pageNumber;
 final  bool hasNextPage;
@JsonKey() final  bool isLoadingMore;
 final  String? loadMoreError;
 final  String? refreshError;

/// Create a copy of ConsultationsState
/// with the given fields replaced by the non-null parameter values.
@JsonKey(includeFromJson: false, includeToJson: false)
@pragma('vm:prefer-inline')
$ConsultationsSuccessCopyWith<ConsultationsSuccess> get copyWith => _$ConsultationsSuccessCopyWithImpl<ConsultationsSuccess>(this, _$identity);



@override
bool operator ==(Object other) {
  return identical(this, other) || (other.runtimeType == runtimeType&&other is ConsultationsSuccess&&const DeepCollectionEquality().equals(other._items, _items)&&(identical(other.filter, filter) || other.filter == filter)&&(identical(other.pageNumber, pageNumber) || other.pageNumber == pageNumber)&&(identical(other.hasNextPage, hasNextPage) || other.hasNextPage == hasNextPage)&&(identical(other.isLoadingMore, isLoadingMore) || other.isLoadingMore == isLoadingMore)&&(identical(other.loadMoreError, loadMoreError) || other.loadMoreError == loadMoreError)&&(identical(other.refreshError, refreshError) || other.refreshError == refreshError));
}


@override
int get hashCode => Object.hash(runtimeType,const DeepCollectionEquality().hash(_items),filter,pageNumber,hasNextPage,isLoadingMore,loadMoreError,refreshError);

@override
String toString() {
  return 'ConsultationsState.success(items: $items, filter: $filter, pageNumber: $pageNumber, hasNextPage: $hasNextPage, isLoadingMore: $isLoadingMore, loadMoreError: $loadMoreError, refreshError: $refreshError)';
}


}

/// @nodoc
abstract mixin class $ConsultationsSuccessCopyWith<$Res> implements $ConsultationsStateCopyWith<$Res> {
  factory $ConsultationsSuccessCopyWith(ConsultationsSuccess value, $Res Function(ConsultationsSuccess) _then) = _$ConsultationsSuccessCopyWithImpl;
@useResult
$Res call({
 List<ConsultationEntity> items, ConsultationFilter filter, int pageNumber, bool hasNextPage, bool isLoadingMore, String? loadMoreError, String? refreshError
});




}
/// @nodoc
class _$ConsultationsSuccessCopyWithImpl<$Res>
    implements $ConsultationsSuccessCopyWith<$Res> {
  _$ConsultationsSuccessCopyWithImpl(this._self, this._then);

  final ConsultationsSuccess _self;
  final $Res Function(ConsultationsSuccess) _then;

/// Create a copy of ConsultationsState
/// with the given fields replaced by the non-null parameter values.
@pragma('vm:prefer-inline') $Res call({Object? items = null,Object? filter = null,Object? pageNumber = null,Object? hasNextPage = null,Object? isLoadingMore = null,Object? loadMoreError = freezed,Object? refreshError = freezed,}) {
  return _then(ConsultationsSuccess(
items: null == items ? _self._items : items // ignore: cast_nullable_to_non_nullable
as List<ConsultationEntity>,filter: null == filter ? _self.filter : filter // ignore: cast_nullable_to_non_nullable
as ConsultationFilter,pageNumber: null == pageNumber ? _self.pageNumber : pageNumber // ignore: cast_nullable_to_non_nullable
as int,hasNextPage: null == hasNextPage ? _self.hasNextPage : hasNextPage // ignore: cast_nullable_to_non_nullable
as bool,isLoadingMore: null == isLoadingMore ? _self.isLoadingMore : isLoadingMore // ignore: cast_nullable_to_non_nullable
as bool,loadMoreError: freezed == loadMoreError ? _self.loadMoreError : loadMoreError // ignore: cast_nullable_to_non_nullable
as String?,refreshError: freezed == refreshError ? _self.refreshError : refreshError // ignore: cast_nullable_to_non_nullable
as String?,
  ));
}


}

/// @nodoc


class ConsultationsFailure implements ConsultationsState {
  const ConsultationsFailure(this.error);
  

 final  String error;

/// Create a copy of ConsultationsState
/// with the given fields replaced by the non-null parameter values.
@JsonKey(includeFromJson: false, includeToJson: false)
@pragma('vm:prefer-inline')
$ConsultationsFailureCopyWith<ConsultationsFailure> get copyWith => _$ConsultationsFailureCopyWithImpl<ConsultationsFailure>(this, _$identity);



@override
bool operator ==(Object other) {
  return identical(this, other) || (other.runtimeType == runtimeType&&other is ConsultationsFailure&&(identical(other.error, error) || other.error == error));
}


@override
int get hashCode => Object.hash(runtimeType,error);

@override
String toString() {
  return 'ConsultationsState.failure(error: $error)';
}


}

/// @nodoc
abstract mixin class $ConsultationsFailureCopyWith<$Res> implements $ConsultationsStateCopyWith<$Res> {
  factory $ConsultationsFailureCopyWith(ConsultationsFailure value, $Res Function(ConsultationsFailure) _then) = _$ConsultationsFailureCopyWithImpl;
@useResult
$Res call({
 String error
});




}
/// @nodoc
class _$ConsultationsFailureCopyWithImpl<$Res>
    implements $ConsultationsFailureCopyWith<$Res> {
  _$ConsultationsFailureCopyWithImpl(this._self, this._then);

  final ConsultationsFailure _self;
  final $Res Function(ConsultationsFailure) _then;

/// Create a copy of ConsultationsState
/// with the given fields replaced by the non-null parameter values.
@pragma('vm:prefer-inline') $Res call({Object? error = null,}) {
  return _then(ConsultationsFailure(
null == error ? _self.error : error // ignore: cast_nullable_to_non_nullable
as String,
  ));
}


}

// dart format on
