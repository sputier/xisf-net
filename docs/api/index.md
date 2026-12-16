# API reference

Every public type of the library, by namespace. The pages are generated from the XML documentation comments of the code.

## Namespace `Eleris.XisfNet`

| Type | Kind | Description |
| --- | --- | --- |
| [`XisfBlockLocation`](Eleris.XisfNet.XisfBlockLocation.md) | enum | Where the bytes of a data block are stored. |
| [`XisfBounds`](Eleris.XisfNet.XisfBounds.md) | struct | The range of the sample values of an image (the `bounds` attribute), required for floating point images. |
| [`XisfByteOrder`](Eleris.XisfNet.XisfByteOrder.md) | enum | The byte order of the items of a data block. |
| [`XisfChannelValues`](Eleris.XisfNet.XisfChannelValues.md) | struct | Four values, one for each of the red, green and blue channels of an image and one for its luminance (CIE L\*). |
| [`XisfChecksumAlgorithm`](Eleris.XisfNet.XisfChecksumAlgorithm.md) | enum | A checksum algorithm of XISF 1.0. |
| [`XisfChecksumException`](Eleris.XisfNet.XisfChecksumException.md) | class | Thrown when the checksum of a data block does not match its content: the file is damaged. |
| [`XisfColorFilterArray`](Eleris.XisfNet.XisfColorFilterArray.md) | record | The color filter array of a raw image (a `ColorFilterArray` element): the repeating pattern of filters over the pixels of the sensor, such as the 2 x 2 `RGGB` of a Bayer matrix. |
| [`XisfColorSpace`](Eleris.XisfNet.XisfColorSpace.md) | enum | The color space of an image (the `colorSpace` attribute). |
| [`XisfComplex128`](Eleris.XisfNet.XisfComplex128.md) | struct | A complex number of two binary128 floating point values ([`XisfFloat128`](Eleris.XisfNet.XisfFloat128.md)), the `Complex128` type of XISF. Its layout, the real part then the imaginary part, is the one of the file. |
| [`XisfComplex32`](Eleris.XisfNet.XisfComplex32.md) | struct | A complex number of two 32-bit floating point values, the `Complex32` type of XISF. Its layout, the real part then the imaginary part, is the one of the file. |
| [`XisfCompression`](Eleris.XisfNet.XisfCompression.md) | record | How the data blocks of a file are compressed when it is written: a codec, an optional byte shuffling step and a level. |
| [`XisfCompressionCodec`](Eleris.XisfNet.XisfCompressionCodec.md) | enum | The compression codecs of XISF 1.0, written in the `compression` attribute of a data block. |
| [`XisfCompressionException`](Eleris.XisfNet.XisfCompressionException.md) | class | Thrown when the data of a compressed block cannot be decompressed: the data is malformed (the file is damaged), or the `compression` attribute names a codec that XISF 1.0 does not define or that this version does not implement. |
| [`XisfDataBlock`](Eleris.XisfNet.XisfDataBlock.md) | class | How a data block is stored in the file it was read from: its location, byte order, checksum and compression, as the attributes of its element say. |
| [`XisfDisplayFunction`](Eleris.XisfNet.XisfDisplayFunction.md) | record | How an image is to be shown (a `DisplayFunction` element): a screen transfer function per channel, as PixInsight stores it. |
| [`XisfException`](Eleris.XisfNet.XisfException.md) | class | Thrown when data does not conform to the XISF 1.0 specification: a bad signature, a truncated file, an invalid XML header, a data block outside the file, inconsistent attributes. |
| [`XisfExternalBlockException`](Eleris.XisfNet.XisfExternalBlockException.md) | class | Thrown when the data block of a distributed unit, in another file (`location="path(...)"`) or another resource (`location="url(...)"`), cannot be reached: a path that leads outside the directories allowed by [`XisfReadOptions.AllowedBlockDirectories`](Eleris.XisfNet.XisfReadOptions.md#eleris-xisfnet-xisfreadoptions-allowedblockdirectories), a URL without [`XisfReadOptions.UrlResolver`](Eleris.XisfNet.XisfReadOptions.md#eleris-xisfnet-xisfreadoptions-urlresolver), a file that does not exist or cannot be opened. |
| [`XisfFile`](Eleris.XisfNet.XisfFile.md) | class | An XISF unit: a monolithic file (`.xisf`), or the header file (`.xish`) of a distributed unit whose blocks are in other files or resources; its images, its standalone properties and its metadata. |
| [`XisfFileExistsException`](Eleris.XisfNet.XisfFileExistsException.md) | class | Thrown by a save in [`XisfSaveMode.CreateNew`](Eleris.XisfNet.XisfSaveMode.md#eleris-xisfnet-xisfsavemode-createnew) mode when something already exists at the target path. |
| [`XisfFitsKeyword`](Eleris.XisfNet.XisfFitsKeyword.md) | record | A FITS header keyword kept with an image (a `FITSKeyword` element). |
| [`XisfFloat128`](Eleris.XisfNet.XisfFloat128.md) | struct | A floating point number in the IEEE 754 binary128 format (quadruple precision: 1 sign bit, 15 exponent bits, 112 fraction bits), the `Float128` type of XISF (section 8.1). .NET has no such number: this structure holds its 16 bytes exactly as stored, so that a value read from a file is written back bit for bit, and converts it to and from [`Double`](https://learn.microsoft.com/dotnet/api/system.double), [`Decimal`](https://learn.microsoft.com/dotnet/api/system.decimal) and text. |
| [`XisfGamma`](Eleris.XisfNet.XisfGamma.md) | struct | The gamma of an RGB working space: the exponent of a power-law transfer function, or the sRGB transfer function. |
| [`XisfIccProfile`](Eleris.XisfNet.XisfIccProfile.md) | class | An ICC color profile embedded in an image (an `ICCProfile` element). |
| [`XisfImage`](Eleris.XisfNet.XisfImage.md) | class | An image of an XISF file: its geometry (any number of dimensions, and channels), the format and order of its samples, its color space, and the FITS keywords and properties attached to it. |
| [`XisfImageOrientation`](Eleris.XisfNet.XisfImageOrientation.md) | enum | The orientation of an image (the `orientation` attribute): the rotation, then the horizontal flip, to apply to the stored pixels to show the image as intended. |
| [`XisfLimitExceededException`](Eleris.XisfNet.XisfLimitExceededException.md) | class | Thrown when a file asks for more than a limit of [`XisfReadOptions`](Eleris.XisfNet.XisfReadOptions.md) allows: a header, a data block or an image larger than the limit. |
| [`XisfPixelStorage`](Eleris.XisfNet.XisfPixelStorage.md) | enum | How the samples of an image with several channels are ordered (the `pixelStorage` attribute). |
| [`XisfProperty`](Eleris.XisfNet.XisfProperty.md) | class | A property of XISF: an identifier, a typed value, and an optional comment and format. |
| [`XisfPropertyCollection`](Eleris.XisfNet.XisfPropertyCollection.md) | class | The properties of a file, of its metadata or of an image, in order. |
| [`XisfPropertyType`](Eleris.XisfNet.XisfPropertyType.md) | enum | The type of an XISF property, named as in the `type` attribute. |
| [`XisfReadOptions`](Eleris.XisfNet.XisfReadOptions.md) | record | Options of [`XisfFile.Open`](Eleris.XisfNet.XisfFile.md#eleris-xisfnet-xisffile-open-system-string-eleris-xisfnet-xisfreadoptions-system-threading-cancellationtoken), [`XisfFile.Read`](Eleris.XisfNet.XisfFile.md#eleris-xisfnet-xisffile-read-system-string-eleris-xisfnet-xisfreadoptions-system-threading-cancellationtoken) and their overloads. |
| [`XisfResolution`](Eleris.XisfNet.XisfResolution.md) | record | The spatial resolution of an image (a `Resolution` element): the number of pixels per unit, horizontally and vertically. |
| [`XisfResolutionUnit`](Eleris.XisfNet.XisfResolutionUnit.md) | enum | The unit of a [`XisfResolution`](Eleris.XisfNet.XisfResolution.md) (the `unit` attribute). |
| [`XisfRgbValues`](Eleris.XisfNet.XisfRgbValues.md) | struct | Three values, one for each of the red, green and blue primaries. |
| [`XisfRgbWorkingSpace`](Eleris.XisfNet.XisfRgbWorkingSpace.md) | record | The RGB working space of an image (an `RGBWorkingSpace` element): the chromaticity coordinates of its primaries, the luminance coefficients and the gamma. |
| [`XisfSampleFormat`](Eleris.XisfNet.XisfSampleFormat.md) | enum | The type of the samples of an image (the `sampleFormat` attribute), with the .NET type that reads them. |
| [`XisfSaveMode`](Eleris.XisfNet.XisfSaveMode.md) | enum | What a save to a path does when a file already exists there. |
| [`XisfSignature`](Eleris.XisfNet.XisfSignature.md) | class | The XML signature of a header, as read: its algorithms and the keys it carries. |
| [`XisfSignatureException`](Eleris.XisfNet.XisfSignatureException.md) | class | Thrown by a read with [`XisfReadOptions.RequireValidSignature`](Eleris.XisfNet.XisfReadOptions.md#eleris-xisfnet-xisfreadoptions-requirevalidsignature) when the signature of the file is not valid. |
| [`XisfSignatureFailure`](Eleris.XisfNet.XisfSignatureFailure.md) | enum | Why a signature is not [`XisfSignatureStatus.Valid`](Eleris.XisfNet.XisfSignatureStatus.md#eleris-xisfnet-xisfsignaturestatus-valid). |
| [`XisfSignatureKeySource`](Eleris.XisfNet.XisfSignatureKeySource.md) | enum | Where the key that checked a signature came from. |
| [`XisfSignaturePlacement`](Eleris.XisfNet.XisfSignaturePlacement.md) | enum | Where the `Signature` element of a signed header is. |
| [`XisfSignatureReference`](Eleris.XisfNet.XisfSignatureReference.md) | record | A reference of the `SignedInfo` of a signature: what it points to, how it is transformed and digested. |
| [`XisfSignatureSigner`](Eleris.XisfNet.XisfSignatureSigner.md) | class | What a trust validator is asked about: the key that checked the signature, and the certificates the file carries. |
| [`XisfSignatureStatus`](Eleris.XisfNet.XisfSignatureStatus.md) | enum | The outcome of the verification of a signature. |
| [`XisfSignatureVerificationOptions`](Eleris.XisfNet.XisfSignatureVerificationOptions.md) | record | Options of [`XisfFile.VerifySignature`](Eleris.XisfNet.XisfFile.md#eleris-xisfnet-xisffile-verifysignature-eleris-xisfnet-xisfsignatureverificationoptions) and of [`XisfReadOptions.SignatureVerification`](Eleris.XisfNet.XisfReadOptions.md#eleris-xisfnet-xisfreadoptions-signatureverification). |
| [`XisfSignatureVerificationResult`](Eleris.XisfNet.XisfSignatureVerificationResult.md) | class | The result of the verification of a signature. |
| [`XisfSigningOptions`](Eleris.XisfNet.XisfSigningOptions.md) | record | Signs the header of a file on save ([`XisfWriteOptions.Signing`](Eleris.XisfNet.XisfWriteOptions.md#eleris-xisfnet-xisfwriteoptions-signing)), with a detached XML signature after the root element, as XISF 1.0 specifies. |
| [`XisfTable`](Eleris.XisfNet.XisfTable.md) | class | The value of a [`XisfPropertyType.Table`](Eleris.XisfNet.XisfPropertyType.md#eleris-xisfnet-xisfpropertytype-table) property (sections 8.4.4.7 and 11.3): rows of cells, each cell a value of the type of the field of its column (an [`Int32`](https://learn.microsoft.com/dotnet/api/system.int32) in an `Int32` column, a `double[]` in an `F64Vector` column...). |
| [`XisfTableField`](Eleris.XisfNet.XisfTableField.md) | class | A field of the structure of a table (section 8.4.4.7, the `Field` element of section 11.2): the identifier and the type of a column, with an optional header (the title of the column) and an optional format specifier for the display of its cells. |
| [`XisfTableStructure`](Eleris.XisfNet.XisfTableStructure.md) | class | The structure of a table (section 8.4.4.7, the `Structure` element of section 11.2): its fields, in the order of the columns. |
| [`XisfThumbnail`](Eleris.XisfNet.XisfThumbnail.md) | class | A small version of an image kept with it (a `Thumbnail` element): two dimensions, 8 or 16 bits per sample. |
| [`XisfWriteOptions`](Eleris.XisfNet.XisfWriteOptions.md) | record | Options of [`XisfFile.Save`](Eleris.XisfNet.XisfFile.md#eleris-xisfnet-xisffile-save-system-string-eleris-xisfnet-xisfwriteoptions-eleris-xisfnet-xisfsavemode-system-threading-cancellationtoken) and its overloads. |
